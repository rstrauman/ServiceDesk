using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ServiceDesk.Host.Files;
using ServiceDesk.IntegrationTests.Http;
using ServiceDesk.SharedKernel.Files;

namespace ServiceDesk.IntegrationTests.Files;

/// <summary>B-007 AC 2 and AC 5: the <c>FileStorage:RootPath</c> guard at startup, and the Development default.</summary>
public sealed class FileStorageStartupTests(ProductionHostFactory production, ServiceDeskFactory development)
    : IClassFixture<ProductionHostFactory>, IClassFixture<ServiceDeskFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Paths that are not fully qualified on the OS running the tests.</summary>
    public static TheoryData<string> RelativeRoots => OperatingSystem.IsWindows()
        ? ["files", "./files", "..\\files", "\\files", "C:files"]
        : ["files", "./files", "../files", "C:\\files"];

    [Theory]
    [InlineData("Production", "")]
    [InlineData("Production", "   ")]
    [InlineData("Staging", "")]
    public void B007_startup_outside_development_fails_without_a_root(string environment, string root) =>
        AssertRefused(Configure(production, environment, root), "is not set");

    [Theory]
    [MemberData(nameof(RelativeRoots))]
    public void B007_startup_outside_development_fails_with_a_relative_root(string root) =>
        AssertRefused(Configure(production, "Production", root), "must be an absolute path");

    [Fact]
    public void B007_startup_outside_development_fails_with_a_root_inside_the_content_root()
    {
        var contentRoot = ContentRoot();

        AssertRefused(Configure(production, "Production", contentRoot), "content root");
        AssertRefused(Configure(production, "Production", Path.Combine(contentRoot, "App_Data", "files")), "content root");
    }

    [Fact]
    public void B007_startup_outside_development_fails_with_a_root_inside_wwwroot()
    {
        AssertRefused(Configure(production, "Production", production.WebRoot), "wwwroot");
        AssertRefused(Configure(production, "Production", Path.Combine(production.WebRoot, "uploads")), "wwwroot");
    }

    [Fact]
    public void B007_startup_outside_development_fails_with_a_root_that_contains_the_content_root()
    {
        var contentRoot = ContentRoot();

        AssertRefused(Configure(production, "Production", Path.GetPathRoot(contentRoot)!), "parent of the application's content root");
        AssertRefused(Configure(production, "Production", System.IO.Directory.GetParent(contentRoot)!.FullName), "parent of the application's content root");
    }

    [Fact]
    public void B007_startup_outside_development_fails_with_a_root_that_contains_wwwroot() =>
        AssertRefused(Configure(production, "Production", System.IO.Directory.GetParent(production.WebRoot)!.FullName), "parent of wwwroot");

    [Theory]
    [InlineData(@"\\?\C:\sd-files")]
    [InlineData(@"\\.\C:\sd-files")]
    [InlineData(@"\\?\UNC\server\share\sd-files")]
    [InlineData("//?/C:/sd-files")]
    [InlineData("//./PhysicalDrive0")]
    public void B007_startup_fails_with_a_device_path_root(string root) =>
        AssertRefused(Configure(production, "Production", root), "device path");

    [Fact]
    public async Task B007_startup_outside_development_succeeds_with_an_absolute_root_outside_the_app()
    {
        using var client = production.CreateClient();

        using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var options = production.Services.GetRequiredService<IOptions<FileStorageOptions>>().Value;
        Assert.Equal(production.FileRoot, options.RootPath);
        Assert.IsType<LocalFileStorage>(production.Services.GetRequiredService<IFileStorage>());
    }

    [Fact]
    public void B007_development_defaults_to_a_per_user_folder_outside_the_repository()
    {
        var root = development.Services.GetRequiredService<IOptions<FileStorageOptions>>().Value.RootPath;
        var environment = development.Services.GetRequiredService<IWebHostEnvironment>();

        Assert.NotNull(root);
        Assert.True(Path.IsPathFullyQualified(root), root);
        Assert.Equal(FileStorageOptions.DevelopmentDefaultRoot(), root);
        Assert.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), root, StringComparison.Ordinal);
        var repositoryRoot = Path.GetFullPath(Path.Combine(environment.ContentRootPath, "..", ".."));
        Assert.False(FileStorageOptionsValidator.IsInside(root, repositoryRoot), $"{root} is inside the repository {repositoryRoot}");
    }

    [Fact]
    public void B007_development_also_refuses_an_explicit_relative_root() =>
        AssertRefused(Configure(development, "Development", "files"), "must be an absolute path");

    [Fact]
    public void B007_uploads_limits_bind_from_configuration_and_default_to_n8()
    {
        var limits = development.Services.GetRequiredService<UploadValidator>().Limits;
        Assert.Equal(UploadLimits.DefaultMaxFileBytes, limits.MaxFileBytes);
        Assert.Equal(UploadLimits.DefaultMaxFilesPerUpload, limits.MaxFilesPerUpload);

        using var configured = development.WithWebHostBuilder(b => b.UseSetting("Uploads:MaxFileBytes", "2048").UseSetting("Uploads:MaxFilesPerUpload", "2"));
        var custom = configured.Services.GetRequiredService<UploadValidator>().Limits;
        Assert.Equal(2048, custom.MaxFileBytes);
        Assert.Equal(2, custom.MaxFilesPerUpload);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("4294967296")] // larger than the int SizeBytes column (DB §4.6)
    public void B007_invalid_upload_limits_fail_at_startup(string maxFileBytes)
    {
        using var factory = development.WithWebHostBuilder(b => b.UseSetting("Uploads:MaxFileBytes", maxFileBytes));

        var error = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        var refusal = Assert.Single(Flatten(error), e => e is OptionsValidationException);
        Assert.StartsWith("Uploads:", refusal.Message, StringComparison.Ordinal);
        AssertRefusedBeforeTheHostRuns(refusal);
    }

    /// <summary>Checked on the raw setting, before any path normalisation, so it means the same on every OS.</summary>
    [Theory]
    [InlineData(@"\\?\C:\sd-files", true)]
    [InlineData(@"\\.\C:\sd-files", true)]
    [InlineData("//?/C:/sd-files", true)]
    [InlineData("//./PhysicalDrive0", true)]
    [InlineData(@"\\?/mixed", true)]
    [InlineData(@"\\server\share\sd-files", false)] // UNC: allowed if absolute on the OS
    [InlineData("/var/lib/servicedesk", false)]
    [InlineData(@"C:\ServiceDesk\files", false)]
    [InlineData("//", false)]
    [InlineData("/./x", false)]
    public void IsDevicePath_matches_the_four_device_prefixes_on_any_os(string root, bool expected) =>
        Assert.Equal(expected, FileStorageOptionsValidator.IsDevicePath(root));

    /// <summary>Paths count as inside regardless of trailing separators; case follows the OS's filesystem.</summary>
    [Fact]
    public void IsInside_compares_whole_path_segments()
    {
        var parent = System.IO.Directory.CreateTempSubdirectory("sd-inside-").FullName;
        try
        {
            Assert.True(FileStorageOptionsValidator.IsInside(parent, parent));
            Assert.True(FileStorageOptionsValidator.IsInside(parent + Path.DirectorySeparatorChar, parent));
            Assert.True(FileStorageOptionsValidator.IsInside(Path.Combine(parent, "a", "b"), parent));
            Assert.True(FileStorageOptionsValidator.IsInside(Path.Combine(parent, "a", "..", "b"), parent));
            Assert.False(FileStorageOptionsValidator.IsInside(parent + "-sibling", parent));
            Assert.False(FileStorageOptionsValidator.IsInside(Path.Combine(parent, ".."), parent));
            Assert.Equal(
                OperatingSystem.IsWindows() || OperatingSystem.IsMacOS(),
                FileStorageOptionsValidator.IsInside(Path.Combine(parent.ToUpperInvariant(), "x"), parent.ToLowerInvariant()));
        }
        finally
        {
            System.IO.Directory.Delete(parent);
        }
    }

    private string ContentRoot() => production.Services.GetRequiredService<IWebHostEnvironment>().ContentRootPath;

    private static WebApplicationFactory<Program> Configure(WebApplicationFactory<Program> factory, string environment, string root) =>
        factory.WithWebHostBuilder(b => b.UseEnvironment(environment).ConfigureAppConfiguration(c =>
            c.AddInMemoryCollection(new Dictionary<string, string?> { ["FileStorage:RootPath"] = root })));

    private static void AssertRefused(WebApplicationFactory<Program> factory, string reason)
    {
        using (factory)
        {
            var error = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

            var refusal = Assert.Single(Flatten(error), e => e is OptionsValidationException);
            Assert.StartsWith("FileStorage:RootPath", refusal.Message, StringComparison.Ordinal);
            Assert.Contains(reason, refusal.Message, StringComparison.Ordinal);
            AssertRefusedBeforeTheHostRuns(refusal);
        }
    }

    /// <summary>
    /// The refusal comes from <c>Program</c> (<c>ValidateLocalFileStorage</c>), before <c>app.Run()</c>. A failure inside
    /// <c>Run</c> disposes the host as it fails, and WebApplicationFactory can then race to an ObjectDisposedException
    /// instead of the reason (seen on the Linux CI runner).
    /// </summary>
    private static void AssertRefusedBeforeTheHostRuns(Exception refusal) =>
        Assert.Contains(nameof(FileStorageExtensions.ValidateLocalFileStorage), refusal.StackTrace, StringComparison.Ordinal);

    private static IEnumerable<Exception> Flatten(Exception error)
    {
        for (Exception? e = error; e is not null; e = e.InnerException)
        {
            yield return e;
            if (e is AggregateException aggregate)
            {
                foreach (var inner in aggregate.InnerExceptions.SelectMany(Flatten))
                {
                    yield return inner;
                }
            }
        }
    }
}
