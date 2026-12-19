using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using ServiceDesk.IntegrationTests.Http;

namespace ServiceDesk.IntegrationTests;

/// <summary>SPA fallback rules from ARCHITECTURE §3.1, against a test-controlled web root.</summary>
public sealed class SpaHostingTests(SpaHostingTests.SpaFactory factory) : IClassFixture<SpaHostingTests.SpaFactory>
{
    private const string _indexMarker = "<!-- sd-test-index -->";

    [Theory]
    [InlineData("/")]
    [InlineData("/workspace/queues/mine")]
    [InlineData("/portal")]
    public async Task GetClientRoute_Production_ReturnsIndexHtml(string path)
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains(_indexMarker, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/api/does-not-exist")]
    [InlineData("/api")]
    [InlineData("/openapi/v1.json")]
    [InlineData("/openapi/unknown")]
    public async Task GetUnknownApiPath_Production_Returns404NotHtml(string path)
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.NotEqual("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.DoesNotContain(_indexMarker, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetMissingStaticFile_Production_Returns404()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/missing-chunk.js", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    /// <summary>
    /// Boots the Host in Production with a temporary web root holding a minimal index.html, and a separate temporary
    /// file-storage root (required outside Development).
    /// </summary>
    public sealed class SpaFactory : WebApplicationFactory<Program>
    {
        private readonly string _webRoot = System.IO.Directory.CreateTempSubdirectory("sd-spa-").FullName;
        private readonly string _fileRoot = System.IO.Directory.CreateTempSubdirectory("sd-spa-files-").FullName;

        public SpaFactory() =>
            File.WriteAllText(Path.Combine(_webRoot, "index.html"), $"<!doctype html><html><body>{_indexMarker}</body></html>");

        protected override void ConfigureWebHost(IWebHostBuilder builder) =>
            builder.UseEnvironment("Production").UseWebRoot(_webRoot).UseSetting("FileStorage:RootPath", _fileRoot)
                .UseSetting("Email:Smtp:Host", ProductionHostFactory.SmtpHost).UseSetting("Email:Smtp:From", ProductionHostFactory.SmtpFrom)
                .UseTestSecrets().UseInMemoryDataProtectionKeys();

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            System.IO.Directory.Delete(_webRoot, recursive: true);
            System.IO.Directory.Delete(_fileRoot, recursive: true);
        }
    }
}
