using System.Net;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ServiceDesk.SharedKernel.Http;

namespace ServiceDesk.IntegrationTests.Http;

/// <summary>B-005 AC 3 (API_CONTRACTS §1.2): XSRF-TOKEN cookie, X-XSRF-TOKEN header, 400 antiforgery-failed.</summary>
public sealed class AntiforgeryTests : IAsyncLifetime
{
    private TestApiHost _host = null!;

    public async ValueTask InitializeAsync() => _host = await TestApiHost.StartAsync(mapExtra: MapEndpoints);

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task B005_safe_api_request_without_cookies_issues_the_token_pair()
    {
        using var response = await _host.RawClient.GetAsync(new Uri("/api/test/sample", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var tokens = XsrfTokens.From(response);

        var readable = tokens.Find(XsrfTokens.RequestCookieName);
        Assert.NotNull(readable);
        Assert.False(readable.HttpOnly);
        Assert.True(readable.Secure);
        Assert.Equal(Microsoft.Net.Http.Headers.SameSiteMode.Strict, readable.SameSite);
        Assert.Equal("/", readable.Path.ToString());
        Assert.False(string.IsNullOrEmpty(tokens.RequestToken));

        var cookie = tokens.Find(XsrfTokens.CookieName);
        Assert.NotNull(cookie);
        Assert.True(cookie.HttpOnly);
        Assert.True(cookie.Secure);
        Assert.Equal(Microsoft.Net.Http.Headers.SameSiteMode.Strict, cookie.SameSite);

        ProblemAssert.HasNoStore(response);
    }

    [Fact]
    public async Task B005_a_401_from_the_api_still_issues_the_token_pair()
    {
        using var response = await _host.RawClient.GetAsync(new Uri("/api/test/secure", UriKind.Relative), Ct);

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.Unauthorized, "unauthenticated");
        Assert.NotNull(XsrfTokens.From(response).RequestToken);
    }

    [Fact]
    public async Task B005_safe_request_that_has_both_cookies_gets_no_new_ones()
    {
        var tokens = await FetchTokensAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/api/test/sample", UriKind.Relative));
        tokens.ApplyTo(request);

        using var response = await _host.RawClient.SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    [Theory]
    [InlineData("/api/test/logo")] // public caching must survive: no Set-Cookie
    [InlineData("/health/live")] // outside /api
    public async Task B005_no_tokens_for_publicly_cacheable_or_non_api_responses(string path)
    {
        using var response = await _host.RawClient.GetAsync(new Uri(path, UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    [Theory]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("PATCH")]
    [InlineData("DELETE")]
    public async Task B005_unsafe_request_without_a_token_returns_400_antiforgery_failed(string method)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), new Uri("/api/test/unsafe", UriKind.Relative));

        using var response = await _host.RawClient.SendAsync(request, Ct);

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.BadRequest, "antiforgery-failed");
        ProblemAssert.HasNoStore(response);
        SecurityHeadersAssert.Present(response);
        Assert.NotNull(XsrfTokens.From(response).RequestToken); // a fresh pair so the SPA can retry
    }

    [Fact]
    public async Task B005_unsafe_request_to_an_unknown_api_route_is_validated_too()
    {
        using var response = await _host.RawClient.PostAsync(new Uri("/api/no-such-endpoint", UriKind.Relative), null, Ct);

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.BadRequest, "antiforgery-failed");
    }

    [Fact]
    public async Task B005_forged_header_returns_400()
    {
        var tokens = await FetchTokensAsync();
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/test/unsafe", UriKind.Relative));
        tokens.ApplyTo(request, header: "forged-token");

        using var response = await _host.RawClient.SendAsync(request, Ct);

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.BadRequest, "antiforgery-failed");
    }

    [Fact]
    public async Task B005_header_from_another_token_pair_returns_400()
    {
        var mine = await FetchTokensAsync();
        var theirs = await FetchTokensAsync();
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/test/unsafe", UriKind.Relative));
        mine.ApplyTo(request, header: theirs.RequestToken);

        using var response = await _host.RawClient.SendAsync(request, Ct);

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.BadRequest, "antiforgery-failed");
    }

    [Fact]
    public async Task B005_header_without_the_antiforgery_cookie_returns_400()
    {
        var tokens = await FetchTokensAsync();
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/test/unsafe", UriKind.Relative));
        request.Headers.Add("Cookie", $"{XsrfTokens.RequestCookieName}={tokens.RequestToken}");
        request.Headers.Add(XsrfTokens.HeaderName, tokens.RequestToken);

        using var response = await _host.RawClient.SendAsync(request, Ct);

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.BadRequest, "antiforgery-failed");
    }

    [Fact]
    public async Task B005_form_field_token_is_not_accepted()
    {
        var tokens = await FetchTokensAsync();
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/test/unsafe", UriKind.Relative))
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = tokens.RequestToken! }),
        };
        request.Headers.Add("Cookie", string.Join("; ", tokens.Cookies.Select(c => $"{c.Name}={c.Value}")));

        using var response = await _host.RawClient.SendAsync(request, Ct);

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.BadRequest, "antiforgery-failed");
    }

    // HttpClient drops empty header values, so these two build the request on the server side; Kestrel passes
    // "X-XSRF-TOKEN:" through as one empty value, as here. null = no header at all (where the framework would
    // read the form and accept the field token).
    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public async Task B005_empty_or_missing_header_with_a_valid_form_field_token_returns_400(string? header)
    {
        var tokens = await FetchTokensAsync();
        var form = Encoding.ASCII.GetBytes($"__RequestVerificationToken={Uri.EscapeDataString(tokens.RequestToken!)}");

        var context = await SendWithHeaderAsync(header, tokens, "/api/test/flagged", "application/x-www-form-urlencoded", new MemoryStream(form), form.Length);

        await AssertAntiforgeryFailedAsync(context);
        Assert.False(_endpointRan);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public async Task B005_empty_or_missing_header_with_a_large_multipart_body_is_rejected_before_the_body_is_read(string? header)
    {
        const int size = 20 * 1024 * 1024;
        var tokens = await FetchTokensAsync();
        var body = new CountingStream(size);

        var context = await SendWithHeaderAsync(header, tokens, "/api/test/flagged-upload", "multipart/form-data; boundary=x", body, size);

        await AssertAntiforgeryFailedAsync(context);
        Assert.False(_endpointRan);
        Assert.Equal(0, body.BytesRead);
    }

    private async Task<HttpContext> SendWithHeaderAsync(string? header, XsrfTokens tokens, string path, string contentType, Stream body, long length)
    {
        var server = (TestServer)_host.Services.GetRequiredService<IServer>();
        return await server.SendAsync(c =>
        {
            c.Request.Method = HttpMethods.Post;
            c.Request.Path = path;
            c.Request.Headers.Cookie = string.Join("; ", tokens.Cookies.Select(cookie => $"{cookie.Name}={cookie.Value}"));
            if (header is not null)
            {
                c.Request.Headers[XsrfTokens.HeaderName] = header;
            }

            c.Request.ContentType = contentType;
            c.Request.ContentLength = length;
            c.Request.Body = body;
        });
    }

    private static async Task AssertAntiforgeryFailedAsync(HttpContext context)
    {
        Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);
        using var reader = new StreamReader(context.Response.Body);
        Assert.Contains("\"code\":\"antiforgery-failed\"", await reader.ReadToEndAsync(Ct), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("PATCH")]
    [InlineData("DELETE")]
    public async Task B005_unsafe_request_with_a_valid_token_passes(string method)
    {
        var tokens = await FetchTokensAsync();
        using var request = new HttpRequestMessage(new HttpMethod(method), new Uri("/api/test/unsafe", UriKind.Relative));
        tokens.ApplyTo(request);

        using var response = await _host.RawClient.SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task B005_form_bound_endpoint_with_a_valid_token_passes()
    {
        // Minimal APIs add antiforgery metadata to IFormFile/form endpoints and require the framework middleware.
        var tokens = await FetchTokensAsync();
        using var form = new MultipartFormDataContent { { new ByteArrayContent([1, 2, 3]), "file", "a.png" } };
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/test/form", UriKind.Relative)) { Content = form };
        tokens.ApplyTo(request);

        using var response = await _host.RawClient.SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("3", await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task B005_reissue_helper_issues_a_new_token_bound_to_the_new_user()
    {
        var anonymous = await FetchTokensAsync();
        using var login = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/test/fake-login", UriKind.Relative));
        anonymous.ApplyTo(login);

        using var loginResponse = await _host.RawClient.SendAsync(login, Ct);

        Assert.Equal(HttpStatusCode.NoContent, loginResponse.StatusCode);
        var reissued = XsrfTokens.From(loginResponse).RequestToken;
        Assert.NotNull(reissued);
        Assert.NotEqual(anonymous.RequestToken, reissued);

        // The new token belongs to "agent"; this test host has no session, so an anonymous request can't use it.
        using var reuse = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/test/unsafe", UriKind.Relative));
        anonymous.ApplyTo(reuse, header: reissued);
        using var reuseResponse = await _host.RawClient.SendAsync(reuse, Ct);
        await ProblemAssert.IsProblemAsync(reuseResponse, HttpStatusCode.BadRequest, "antiforgery-failed");
    }

    private volatile bool _endpointRan;

    private void MapEndpoints(RouteGroupBuilder api)
    {
        api.MapPost("/flagged", () =>
        {
            _endpointRan = true;
            return TypedResults.NoContent();
        });
        api.MapPost("/flagged-upload", () =>
        {
            _endpointRan = true;
            return TypedResults.NoContent();
        }).WithUploadLimit();
        api.MapPost("/form", (IFormFile file) => TypedResults.Ok(file.Length));
        api.MapMethods("/unsafe", ["POST", "PUT", "PATCH", "DELETE"], () => TypedResults.NoContent());

        // Stands in for B-012's login: sign in, then reissue for the new principal.
        api.MapPost("/fake-login", (HttpContext context, IAntiforgeryTokenIssuer issuer) =>
        {
            context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "agent")], "Test"));
            issuer.Reissue(context);
            return TypedResults.NoContent();
        });
    }

    private Task<XsrfTokens> FetchTokensAsync() => XsrfTokens.FetchAsync(_host.RawClient, _host.RawClient.BaseAddress!, Ct);
}

/// <summary>A zero-filled body of a given length that counts how much of it was read.</summary>
internal sealed class CountingStream(long length) : Stream
{
    private long _position;

    public long BytesRead => Interlocked.Read(ref _position);

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => length;

    public override long Position
    {
        get => BytesRead;
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        var n = (int)Math.Min(count, length - BytesRead);
        Array.Clear(buffer, offset, n);
        Interlocked.Add(ref _position, n);
        return n;
    }

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
