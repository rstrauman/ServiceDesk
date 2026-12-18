using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ServiceDesk.IntegrationTests.Http;

/// <summary>
/// B-005 AC 5: the SPA shell and static files never need a session, even if a deny-all authorization fallback
/// policy is configured, because email links open the shell before sign-in (SECURITY §1). B-012 AC 3: the real host
/// has no fallback policy at all; policies go per endpoint group (API_CONTRACTS §1.2).
/// </summary>
public sealed class AnonymousShellTests : IClassFixture<ProductionHostFactory>, IDisposable
{
    private readonly ProductionHostFactory _factory;
    private readonly WebApplicationFactory<Program> _denyAll;

    public AnonymousShellTests(ProductionHostFactory factory)
    {
        _factory = factory;
        _denyAll = factory.WithDenyAllFallbackPolicy();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("/", "text/html")]
    [InlineData("/verify-email?token=abc", "text/html")]
    [InlineData(ProductionHostFactory.MainScript, "text/javascript")]
    public async Task B005_shell_and_static_files_are_anonymous_under_a_deny_all_policy(string path, string mediaType)
    {
        using var client = _denyAll.CreateClient();

        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(mediaType, response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task B005_health_is_anonymous_under_a_deny_all_policy()
    {
        using var client = _denyAll.CreateClient();

        using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task B005_the_deny_all_policy_is_in_force_for_the_api()
    {
        // Proves the tests above are not vacuous: authorization runs and the policy denies what isn't anonymous.
        using var client = _denyAll.CreateClient();

        using var response = await client.GetAsync(new Uri("/api/does-not-exist", UriKind.Relative), Ct);

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.Unauthorized, "unauthenticated");
    }

    [Fact]
    public async Task B012_the_real_host_has_no_fallback_policy_and_the_shell_health_and_unknown_api_paths_stay_anonymous()
    {
        using var client = _factory.CreateClient();

        Assert.Null(_factory.Services.GetRequiredService<IOptions<AuthorizationOptions>>().Value.FallbackPolicy);
        Assert.Null(await _factory.Services.GetRequiredService<IAuthorizationPolicyProvider>().GetFallbackPolicyAsync());

        using var shell = await client.GetAsync(new Uri("/", UriKind.Relative), Ct);
        Assert.Equal(HttpStatusCode.OK, shell.StatusCode);
        Assert.Contains(ProductionHostFactory.IndexMarker, await shell.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);

        using var deepLink = await client.GetAsync(new Uri("/login?returnUrl=%2Fworkspace", UriKind.Relative), Ct);
        Assert.Equal(HttpStatusCode.OK, deepLink.StatusCode);

        using var health = await client.GetAsync(new Uri("/health/live", UriKind.Relative), Ct);
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);

        // With a fallback policy this would be a 401: unmatched API paths fall back to an endpoint with no policy.
        using var unknown = await client.GetAsync(new Uri("/api/does-not-exist", UriKind.Relative), Ct);
        await ProblemAssert.IsProblemAsync(unknown, HttpStatusCode.NotFound, "not-found");
    }

    public void Dispose() => _denyAll.Dispose();
}
