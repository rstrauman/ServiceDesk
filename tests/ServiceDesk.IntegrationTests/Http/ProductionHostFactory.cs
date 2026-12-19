using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ServiceDesk.IntegrationTests.Http;

/// <summary>
/// The real Program in Production over HTTPS (<c>https://servicedesk.test</c>, not localhost), with a temporary
/// web root holding a built-SPA stand-in: <c>index.html</c> and a hashed <c>main-*.js</c>, and a separate temporary
/// file-storage root (<c>FileStorage:RootPath</c> is required outside Development), and an SMTP host and sender
/// (<c>Email:Smtp:Host</c> and <c>From</c> are required outside Development, D-048; nothing is sent, the jobs are off).
/// It has no database, so its Data Protection keys are kept in memory (<see cref="TestDataProtection"/>).
/// </summary>
public sealed class ProductionHostFactory : WebApplicationFactory<Program>
{
    public const string IndexMarker = "<!-- sd-test-index -->";
    public const string MainScript = "/main-TEST1234.js";
    public const string SmtpHost = "smtp.servicedesk.test";
    public const string SmtpFrom = "ServiceDesk <noreply@servicedesk.test>";

    private readonly string _webRoot = System.IO.Directory.CreateTempSubdirectory("sd-prod-").FullName;
    private readonly string _fileRoot = System.IO.Directory.CreateTempSubdirectory("sd-prod-files-").FullName;

    public ProductionHostFactory()
    {
        File.WriteAllText(Path.Combine(_webRoot, "index.html"), $"<!doctype html><html><body>{IndexMarker}</body></html>");
        File.WriteAllText(Path.Combine(_webRoot, MainScript.TrimStart('/')), "console.log('main');");
        ClientOptions.BaseAddress = new Uri("https://servicedesk.test");
    }

    /// <summary>Adds a deny-all authorization fallback policy, as a careless B-012 might.</summary>
    public WebApplicationFactory<Program> WithDenyAllFallbackPolicy() =>
        WithWebHostBuilder(b => b.ConfigureTestServices(services =>
        {
            services.AddAuthentication(NoUserHandler.SchemeName).AddScheme<AuthenticationSchemeOptions, NoUserHandler>(NoUserHandler.SchemeName, null);
            services.Configure<AuthorizationOptions>(o => o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
        }));

    public WebApplicationFactory<Program> WithConnectionString(string connectionString) =>
        WithWebHostBuilder(b => b.ConfigureAppConfiguration(c =>
            c.AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:ServiceDesk"] = connectionString })));

    public string WebRoot => _webRoot;

    public string FileRoot => _fileRoot;

    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder.UseEnvironment("Production").UseWebRoot(_webRoot).UseSetting("FileStorage:RootPath", _fileRoot)
            .UseSetting("Email:Smtp:Host", SmtpHost).UseSetting("Email:Smtp:From", SmtpFrom)
            .UseTestSecrets().UseInMemoryDataProtectionKeys();

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        System.IO.Directory.Delete(_webRoot, recursive: true);
        System.IO.Directory.Delete(_fileRoot, recursive: true);
    }

    /// <summary>Never authenticates anyone, so every authorization challenge is a 401.</summary>
    private sealed class NoUserHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string SchemeName = "NoUser";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(AuthenticateResult.NoResult());
    }
}

internal static class SecurityHeadersAssert
{
    public const string Csp =
        "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; font-src 'self'; "
        + "connect-src 'self'; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'";

    /// <summary>SECURITY §5 / D-022 headers. HSTS is checked separately because it depends on environment and scheme.</summary>
    public static void Present(HttpResponseMessage response)
    {
        Assert.Equal(Csp, Single(response, "Content-Security-Policy"));
        Assert.Equal("nosniff", Single(response, "X-Content-Type-Options"));
        Assert.Equal("strict-origin-when-cross-origin", Single(response, "Referrer-Policy"));
        Assert.Equal("DENY", Single(response, "X-Frame-Options"));
    }

    public static string? Hsts(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Strict-Transport-Security", out var values) ? Assert.Single(values) : null;

    private static string Single(HttpResponseMessage response, string name) =>
        Assert.Single(response.Headers.TryGetValues(name, out var values) ? values : []);
}
