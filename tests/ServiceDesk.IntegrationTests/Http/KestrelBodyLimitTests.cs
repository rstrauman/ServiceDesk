using System.Net;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace ServiceDesk.IntegrationTests.Http;

/// <summary>
/// Chunked bodies (no Content-Length) over a real socket: Kestrel enforces the per-request limit that
/// RequestBodyLimitMiddleware sets. The server-wide 1 MB cap is lifted here, so a 413 can only come from
/// the middleware (the cap itself is checked in HostPipelineTests).
/// </summary>
public sealed class KestrelBodyLimitTests : IAsyncLifetime
{
    private const int _overOneMegabyte = (1024 * 1024) + 1;

    // Over-limit bodies are exactly 1 byte over: Kestrel closes the connection after the 413, and on
    // Windows a close with much unread data becomes a TCP reset that can discard the response.
    private TestApiHost _host = null!;

    public async ValueTask InitializeAsync() => _host = await TestApiHost.StartAsync(kestrel: true, removeServerBodyCap: true);

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task N11_chunked_json_over_1_MB_to_a_json_endpoint_returns_413_problem()
    {
        var json = $$"""{"name":"{{new string('x', _overOneMegabyte)}}","status":"inProgress","at":null}""";
        using var response = await PostChunkedAsync("/api/test/sample", "application/json", Encoding.UTF8.GetBytes(json));

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.RequestEntityTooLarge, "payload-too-large");
        ProblemAssert.HasNoStore(response);
    }

    [Fact]
    public async Task N11_chunked_body_over_1_MB_read_as_a_stream_returns_413_problem()
    {
        using var response = await PostChunkedAsync("/api/test/body", "application/octet-stream", new byte[_overOneMegabyte]);

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.RequestEntityTooLarge, "payload-too-large");
        ProblemAssert.HasNoStore(response);
    }

    [Fact]
    public async Task N11_chunked_multipart_over_1_MB_to_an_opted_in_endpoint_is_accepted()
    {
        using var response = await PostChunkedAsync("/api/test/upload", "multipart/form-data; boundary=x", new byte[2 * 1024 * 1024]);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("""{"length":2097152}""", await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task N11_chunked_multipart_over_1_MB_to_an_endpoint_without_opt_in_returns_413_problem()
    {
        using var response = await PostChunkedAsync("/api/test/body", "multipart/form-data; boundary=x", new byte[_overOneMegabyte]);

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.RequestEntityTooLarge, "payload-too-large");
        ProblemAssert.HasNoStore(response);
    }

    [Fact]
    public async Task N11_chunked_multipart_over_51_MB_to_an_opted_in_endpoint_returns_413_problem()
    {
        using var response = await PostChunkedAsync("/api/test/upload", "multipart/form-data; boundary=x", new byte[(51 * 1024 * 1024) + 1]);

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.RequestEntityTooLarge, "payload-too-large");
        ProblemAssert.HasNoStore(response);
    }

    [Fact]
    public async Task B005_oversized_chunked_body_is_logged_at_information_not_error()
    {
        using var response = await PostChunkedAsync("/api/test/body", "application/octet-stream", new byte[_overOneMegabyte]);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.DoesNotContain(_host.Logs.Entries, e => e.Level >= LogLevel.Warning && e.Exception is BadHttpRequestException);
        Assert.Contains(_host.Logs.Entries, e => e.Level == LogLevel.Information && e.Exception is BadHttpRequestException);
    }

    private async Task<HttpResponseMessage> PostChunkedAsync(string path, string contentType, byte[] body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, new Uri(path, UriKind.Relative))
        {
            Content = new StreamContent(new MemoryStream(body)),
        };
        request.Content.Headers.ContentType = System.Net.Http.Headers.MediaTypeHeaderValue.Parse(contentType);
        request.Headers.TransferEncodingChunked = true;

        using (request)
        {
            return await _host.Client.SendAsync(request, Ct);
        }
    }
}
