using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using ServiceDesk.SharedKernel.Http;

namespace ServiceDesk.IntegrationTests.Http;

/// <summary>N-11 / API_CONTRACTS §1.1: <c>no-store</c> by default; public caching only when it is safe to share.</summary>
public sealed class PublicCachingTests : IAsyncLifetime
{
    private TestApiHost _host = null!;

    public async ValueTask InitializeAsync() => _host = await TestApiHost.StartAsync();

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("GET")]
    [InlineData("HEAD")]
    public async Task N11_anonymous_get_or_head_of_a_cacheable_endpoint_is_public(string method)
    {
        using var response = await SendAsync(new HttpMethod(method), "/api/test/logo");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("public, max-age=300", response.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task N11_cacheable_endpoint_error_is_no_store()
    {
        using var response = await SendAsync(HttpMethod.Get, "/api/test/logo-missing");

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.NotFound, "not-found");
        ProblemAssert.HasNoStore(response);
    }

    [Fact]
    public async Task N11_cacheable_endpoint_post_is_no_store()
    {
        using var response = await SendAsync(HttpMethod.Post, "/api/test/logo");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        ProblemAssert.HasNoStore(response);
    }

    [Fact]
    public async Task N11_cacheable_endpoint_response_with_set_cookie_is_no_store()
    {
        using var response = await SendAsync(HttpMethod.Get, "/api/test/logo-with-cookie");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.Contains("Set-Cookie"));
        ProblemAssert.HasNoStore(response);
    }

    [Fact]
    public async Task N11_cacheable_endpoint_for_an_authenticated_caller_is_no_store()
    {
        using var response = await SendAsync(HttpMethod.Get, "/api/test/logo", authenticated: true);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        ProblemAssert.HasNoStore(response);
    }

    [Fact]
    public async Task N11_cacheable_endpoint_keeps_no_store_set_by_other_middleware()
    {
        using var response = await SendAsync(HttpMethod.Get, "/api/test/logo-private");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        ProblemAssert.HasNoStore(response);
    }

    [Fact]
    public async Task N11_public_caching_on_an_endpoint_requiring_authorization_fails_startup()
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => TestApiHost.StartAsync(mapExtra: api =>
            api.MapGet("/my-avatar", () => TypedResults.Ok())
                .WithMetadata(new AuthorizeAttribute())
                .AllowPublicCaching(TimeSpan.FromMinutes(5))));

        Assert.Contains("AllowPublicCaching", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task N11_public_caching_with_allow_anonymous_overriding_authorization_starts()
    {
        // Starting is the assertion: AllowAnonymous wins over the authorize metadata, as in AuthorizationMiddleware.
        await using var host = await TestApiHost.StartAsync(mapExtra: api =>
            api.MapGet("/branding-logo", () => TypedResults.Ok())
                .WithMetadata(new AuthorizeAttribute())
                .AllowAnonymous()
                .AllowPublicCaching(TimeSpan.FromMinutes(5)));

        Assert.NotNull(host.Client);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, bool authenticated = false)
    {
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        if (authenticated)
        {
            request.Headers.Add(TestApiHost.AuthenticatedHeader, "1");
        }

        return await _host.Client.SendAsync(request, Ct);
    }
}
