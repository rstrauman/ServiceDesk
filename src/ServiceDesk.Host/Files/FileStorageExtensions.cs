using System.Reflection;
using Microsoft.Extensions.Options;
using ServiceDesk.SharedKernel.Files;

namespace ServiceDesk.Host.Files;

/// <summary>Configuration section <c>FileStorage</c> (ARCHITECTURE §3.4).</summary>
internal sealed class FileStorageOptions
{
    public const string SectionName = "FileStorage";

    /// <summary>
    /// Absolute folder for stored files, outside the content root and <c>wwwroot</c>. Required outside Development;
    /// in Development it defaults to <see cref="DevelopmentDefaultRoot"/>.
    /// </summary>
    public string? RootPath { get; set; }

    /// <summary>A per-user application-data folder, outside the repository.</summary>
    public static string? DevelopmentDefaultRoot()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return string.IsNullOrEmpty(appData) ? null : Path.Combine(appData, "ServiceDesk", "files");
    }
}

/// <summary>
/// The startup guard for <see cref="FileStorageOptions.RootPath"/>: it must be an absolute, non-device path that is
/// neither inside (or equal to) nor a parent of the content root or the web root. Messages name the setting and the
/// reason only.
/// </summary>
internal sealed class FileStorageOptionsValidator(IWebHostEnvironment environment) : IValidateOptions<FileStorageOptions>
{
    private static readonly StringComparison _pathComparison =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    public ValidateOptionsResult Validate(string? name, FileStorageOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var root = options.RootPath;
        if (string.IsNullOrWhiteSpace(root))
        {
            return Fail("is not set");
        }

        if (IsDevicePath(root))
        {
            return Fail(@"must not be a device path (\\?\ or \\.\)");
        }

        if (!Path.IsPathFullyQualified(root))
        {
            return Fail("must be an absolute path");
        }

        if (IsInside(root, environment.ContentRootPath))
        {
            return Fail("must not be inside the application's content root");
        }

        if (IsInside(environment.ContentRootPath, root))
        {
            return Fail("must not be a parent of the application's content root");
        }

        if (!string.IsNullOrEmpty(environment.WebRootPath))
        {
            if (IsInside(root, environment.WebRootPath))
            {
                return Fail("must not be inside wwwroot");
            }

            if (IsInside(environment.WebRootPath, root))
            {
                return Fail("must not be a parent of wwwroot");
            }
        }

        return ValidateOptionsResult.Success;
    }

    /// <summary>True when <paramref name="path"/> is <paramref name="folder"/> or lies below it.</summary>
    internal static bool IsInside(string path, string folder)
    {
        var full = WithTrailingSeparator(Path.GetFullPath(path));
        var parent = WithTrailingSeparator(Path.GetFullPath(folder));
        return full.StartsWith(parent, _pathComparison);
    }

    /// <summary><c>\\?\</c> and <c>\\.\</c> (either slash) bypass Win32 path normalisation; refused on every OS.</summary>
    internal static bool IsDevicePath(string path) =>
        path.Length >= 4
        && path[0] is '\\' or '/' && path[1] is '\\' or '/'
        && path[2] is '?' or '.'
        && path[3] is '\\' or '/';

    private static string WithTrailingSeparator(string path) =>
        Path.EndsInDirectorySeparator(path) ? path : path + Path.DirectorySeparatorChar;

    private ValidateOptionsResult Fail(string problem) =>
        ValidateOptionsResult.Fail(
            $"FileStorage:RootPath {problem} (environment: {environment.EnvironmentName}). "
            + "Set it to an absolute folder outside the application and wwwroot (ARCHITECTURE §3.4).");
}

public static class FileStorageExtensions
{
    /// <summary>
    /// Registers <see cref="IFileStorage"/> (local filesystem), <see cref="UploadValidator"/> and their options.
    /// Startup fails if <c>FileStorage:RootPath</c> is unsafe; only Development has a default.
    /// </summary>
    public static IServiceCollection AddLocalFileStorage(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var storage = services.AddOptions<FileStorageOptions>()
            .Bind(configuration.GetSection(FileStorageOptions.SectionName))
            .PostConfigure<IHostEnvironment>((o, environment) =>
            {
                if (string.IsNullOrWhiteSpace(o.RootPath) && environment.IsDevelopment())
                {
                    o.RootPath = FileStorageOptions.DevelopmentDefaultRoot();
                }
            });

        // The build-time OpenAPI export starts the host in Production without configuration; it stores no files.
        if (!IsOpenApiDocumentGeneration())
        {
            storage.ValidateOnStart();
        }

        services.AddSingleton<IValidateOptions<FileStorageOptions>, FileStorageOptionsValidator>();

        services.AddOptions<UploadLimits>()
            .Bind(configuration.GetSection(UploadLimits.SectionName))
            .Validate(o => o.MaxFileBytes is > 0 and <= int.MaxValue && o.MaxFilesPerUpload > 0,
                "Uploads: MaxFileBytes must be between 1 and 2147483647 and MaxFilesPerUpload must be positive.")
            .ValidateOnStart();

        services.AddSingleton<IFileStorage, LocalFileStorage>();
        services.AddSingleton<UploadValidator>();
        return services;
    }

    /// <summary>
    /// Validates <c>FileStorage</c> and <c>Uploads</c> right after <c>Build()</c>, before the host runs, like
    /// <c>ProductionDatabaseGuard</c>: an unsafe root throws <see cref="OptionsValidationException"/> from
    /// <c>Program</c> itself. <c>ValidateOnStart</c> alone only fails inside <c>app.Run()</c>, which disposes the
    /// host as it fails; a host started by <c>WebApplicationFactory</c> can then report an
    /// <see cref="ObjectDisposedException"/> instead of the reason.
    /// </summary>
    public static WebApplication ValidateLocalFileStorage(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        if (!IsOpenApiDocumentGeneration())
        {
            _ = app.Services.GetRequiredService<IOptions<FileStorageOptions>>().Value;
            _ = app.Services.GetRequiredService<IOptions<UploadLimits>>().Value;
        }

        return app;
    }

    private static bool IsOpenApiDocumentGeneration() =>
        Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider";
}
