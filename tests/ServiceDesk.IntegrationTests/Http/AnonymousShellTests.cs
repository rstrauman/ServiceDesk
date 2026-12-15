using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ServiceDesk.IntegrationTests.Http;

/// <summary>
/// B-005 AC 5: the SPA shell and static files never need a session, even if a deny-all authorization fallback
/// policy is configured, because email links open the shell before sign-in (SECURITY §1).
/// </summary>
public sealed class AnonymousShellTests : IClassFixture<ProductionHostFactory>, IDisposable
{
    private readonly WebApplicationFactory<Program> _denyAll;

    public AnonymousShellTests(ProductionHostFactory factory) => _denyAll = factory.WithDenyAllFallbackPolicy();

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

    public void Dispose() => _denyAll.Dispose();
}
