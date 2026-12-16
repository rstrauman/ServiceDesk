using System.Net;

namespace ServiceDesk.IntegrationTests.Http;

/// <summary>B-005 AC 1–2: security headers on every response (SECURITY §5, N-12) and the cookie baseline (D-022).</summary>
public sealed class SecurityHeadersTests(ProductionHostFactory production, ServiceDeskFactory development)
    : IClassFixture<ProductionHostFactory>, IClassFixture<ServiceDeskFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("/", HttpStatusCode.OK)] // SPA shell (fallback)
    [InlineData("/portal/tickets/1001", HttpStatusCode.OK)] // client route
    [InlineData(ProductionHostFactory.MainScript, HttpStatusCode.OK)] // static file
    [InlineData("/missing-chunk.js", HttpStatusCode.NotFound)]
    [InlineData("/api/does-not-exist", HttpStatusCode.NotFound)] // API error
    [InlineData("/health/live", HttpStatusCode.OK)]
    public async Task B005_production_responses_carry_security_headers_and_hsts(string path, HttpStatusCode status)
    {
        using var client = production.CreateClient();

        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), Ct);

        Assert.Equal(status, response.StatusCode);
        SecurityHeadersAssert.Present(response);
        Assert.Equal("max-age=31536000", SecurityHeadersAssert.Hsts(response));
    }

    [Theory]
    [InlineData("https://localhost")]
    [InlineData("https://127.0.0.1")]
    [InlineData("https://[::1]")]
    public async Task B005_no_hsts_for_loopback_hosts(string baseAddress)
    {
        using var client = production.CreateClient(new() { BaseAddress = new Uri(baseAddress) });

        using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        SecurityHeadersAssert.Present(response);
        Assert.Null(SecurityHeadersAssert.Hsts(response));
    }

    [Fact]
    public async Task B005_development_sends_security_headers_but_no_hsts_even_over_https()
    {
        using var client = development.CreateClient(new() { BaseAddress = new Uri("https://servicedesk.test") });

        using var response = await client.GetAsync(new Uri("/api/does-not-exist", UriKind.Relative), Ct);

        SecurityHeadersAssert.Present(response);
        Assert.Null(SecurityHeadersAssert.Hsts(response));
    }

    [Fact]
    public async Task B005_no_https_redirection_for_api_over_http()
    {
        using var client = production.CreateClient(new() { BaseAddress = new Uri("http://servicedesk.test"), AllowAutoRedirect = false });

        using var response = await client.GetAsync(new Uri("/api/does-not-exist", UriKind.Relative), Ct);

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.NotFound, "not-found");
        SecurityHeadersAssert.Present(response);
        Assert.Null(SecurityHeadersAssert.Hsts(response)); // HSTS is only meaningful over HTTPS.
    }

    [Fact]
    public async Task B005_unhandled_exception_response_keeps_security_headers()
    {
        await using var host = await TestApiHost.StartAsync();

        using var response = await host.Client.GetAsync(new Uri("/api/test/throw", UriKind.Relative), Ct);

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.InternalServerError, "server-error");
        SecurityHeadersAssert.Present(response);
    }

    [Fact]
    public async Task B005_cookie_policy_forces_secure_and_samesite_strict_on_every_cookie()
    {
        // The endpoint appends "session" with no options at all.
        await using var host = await TestApiHost.StartAsync();

        using var response = await host.RawClient.GetAsync(new Uri("/api/test/logo-with-cookie", UriKind.Relative), Ct);

        var session = XsrfTokens.From(response).Find("session");
        Assert.NotNull(session);
        Assert.True(session.Secure);
        Assert.Equal(Microsoft.Net.Http.Headers.SameSiteMode.Strict, session.SameSite);
    }
}
