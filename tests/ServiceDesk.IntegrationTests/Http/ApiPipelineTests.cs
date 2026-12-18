using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.Logging;

namespace ServiceDesk.IntegrationTests.Http;

/// <summary>N-11 / API_CONTRACTS §1.1, §1.3 through the test-only host (endpoints that exist only in tests).</summary>
public sealed class ApiPipelineTests : IAsyncLifetime
{
    private TestApiHost _host = null!;

    public async ValueTask InitializeAsync() => _host = await TestApiHost.StartAsync();

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task N11_unhandled_exception_returns_generic_500_without_leaking_details()
    {
        // A browser-like Accept header would get the HTML developer exception page if it were reachable.
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/api/test/throw", UriKind.Relative));
        request.Headers.Accept.ParseAdd("text/html");
        using var response = await _host.Client.SendAsync(request, Ct);

        var body = await ProblemAssert.IsProblemAsync(response, HttpStatusCode.InternalServerError, "server-error");
        ProblemAssert.HasNoStore(response);
        Assert.Equal("An unexpected error occurred.", body.GetProperty("title").GetString());
        Assert.False(body.TryGetProperty("detail", out _));
        var raw = body.GetRawText();
        Assert.DoesNotContain(TestApiHost.LeakMarker, raw, StringComparison.Ordinal);
        Assert.DoesNotContain("InvalidOperationException", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("TestApiHost", raw, StringComparison.Ordinal);
    }

    [Fact]
    public async Task N11_log_lines_during_a_request_carry_its_trace_id_and_the_exception_is_logged()
    {
        using var response = await _host.Client.GetAsync(new Uri("/api/test/throw", UriKind.Relative), Ct);
        var correlationId = Assert.Single(response.Headers.GetValues("X-Correlation-Id"));

        var requestLogs = _host.Logs.Entries
            .Where(e => e.Scope.TryGetValue("TraceId", out var traceId) && Equals(traceId, correlationId))
            .ToList();
        Assert.Contains(requestLogs, e => e.Category == TestApiHost.TestLogCategory);
        var error = Assert.Single(requestLogs, e => e.Level == LogLevel.Error);
        var exception = Assert.IsType<InvalidOperationException>(error.Exception);
        Assert.Equal(TestApiHost.LeakMarker, exception.Message);

        // Every entry written by the endpoint or the exception handler is inside the request scope.
        Assert.DoesNotContain(_host.Logs.Entries, e =>
            (e.Category == TestApiHost.TestLogCategory || e.Level == LogLevel.Error) && !requestLogs.Contains(e));
    }

    [Fact]
    public async Task N11_server_error_problem_returned_by_an_endpoint_is_scrubbed()
    {
        using var response = await _host.Client.GetAsync(new Uri("/api/test/server-problem", UriKind.Relative), Ct);

        var body = await ProblemAssert.IsProblemAsync(response, HttpStatusCode.InternalServerError, "server-error");
        Assert.DoesNotContain(TestApiHost.LeakMarker, body.GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task N11_wrong_method_returns_405_problem()
    {
        using var response = await _host.Client.DeleteAsync(new Uri("/api/test/sample", UriKind.Relative), Ct);

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.MethodNotAllowed, "method-not-allowed");
        ProblemAssert.HasNoStore(response);
    }

    [Fact]
    public async Task N11_coded_problem_from_an_endpoint_keeps_its_code_title_and_detail()
    {
        using var response = await _host.Client.GetAsync(new Uri("/api/test/invalid-transition", UriKind.Relative), Ct);

        var body = await ProblemAssert.IsProblemAsync(response, HttpStatusCode.Conflict, "invalid-transition");
        ProblemAssert.HasNoStore(response);
        Assert.Equal("This status change is not allowed.", body.GetProperty("title").GetString());
        Assert.Equal("A ticket needs an assignee first.", body.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task N11_validation_problem_has_errors_keyed_by_camel_case_field_path()
    {
        using var response = await _host.Client.GetAsync(new Uri("/api/test/validation", UriKind.Relative), Ct);

        var body = await ProblemAssert.IsProblemAsync(response, HttpStatusCode.BadRequest, "validation");
        var errors = body.GetProperty("errors");
        Assert.Equal(["attachments[1].fileName", "title"], errors.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal("Title must be 5–200 characters.", errors.GetProperty("title")[0].GetString());
    }

    [Fact]
    public async Task N11_malformed_json_body_returns_400_problem_without_parser_details()
    {
        using var content = new StringContent("{ \"name\": ", Encoding.UTF8, "application/json");
        using var response = await _host.Client.PostAsync(new Uri("/api/test/sample", UriKind.Relative), content, Ct);

        var body = await ProblemAssert.IsProblemAsync(response, HttpStatusCode.BadRequest, "validation");
        Assert.False(body.TryGetProperty("detail", out _));
    }

    [Theory]
    [InlineData("""{ "value": "5" }""", HttpStatusCode.BadRequest)]
    [InlineData("""{ "value": 5 }""", HttpStatusCode.OK)]
    public async Task Body_number_is_accepted_only_as_a_json_number(string json, HttpStatusCode expected)
    {
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await _host.Client.PostAsync(new Uri("/api/test/count", UriKind.Relative), content, Ct);

        if (expected == HttpStatusCode.OK)
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("""{"value":5}""", await response.Content.ReadAsStringAsync(Ct));
        }
        else
        {
            await ProblemAssert.IsProblemAsync(response, HttpStatusCode.BadRequest, "validation");
        }
    }

    [Fact]
    public async Task Api_success_response_uses_json_conventions_and_shared_headers()
    {
        using var response = await _host.Client.GetAsync(new Uri("/api/test/sample", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        ProblemAssert.HasNoStore(response);
        Assert.Matches("^[0-9a-f]{32}$", Assert.Single(response.Headers.GetValues("X-Correlation-Id")));
        Assert.Equal(
            """{"name":null,"status":"inProgress","at":"2026-12-13T09:15:00.123Z"}""",
            await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task N11_json_body_of_exactly_1_MB_is_accepted()
    {
        using var content = new ByteArrayContent(new byte[1024 * 1024]);
        content.Headers.ContentType = new("application/json");
        using var response = await _host.Client.PostAsync(new Uri("/api/test/body", UriKind.Relative), content, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("""{"length":1048576}""", await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task N11_json_body_over_1_MB_returns_413_problem()
    {
        using var content = new ByteArrayContent(new byte[(1024 * 1024) + 1]);
        content.Headers.ContentType = new("application/json");
        using var response = await _host.Client.PostAsync(new Uri("/api/test/body", UriKind.Relative), content, Ct);

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.RequestEntityTooLarge, "payload-too-large");
        ProblemAssert.HasNoStore(response);
    }

    [Fact]
    public async Task N11_exception_during_routing_returns_generic_500_problem()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/api/test/routing-throws/1", UriKind.Relative));
        request.Headers.Accept.ParseAdd("text/html");
        using var response = await _host.Client.SendAsync(request, Ct);

        var body = await ProblemAssert.IsProblemAsync(response, HttpStatusCode.InternalServerError, "server-error");
        ProblemAssert.HasNoStore(response);
        Assert.DoesNotContain(TestApiHost.LeakMarker, body.GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task N11_short_circuit_after_routing_still_gets_problem_details_and_headers()
    {
        using var response = await _host.Client.GetAsync(new Uri("/api/test/secure", UriKind.Relative), Ct);

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.Unauthorized, "unauthenticated");
        ProblemAssert.HasNoStore(response);
    }

    [Theory]
    [InlineData("/api/test/body", "multipart/form-data; boundary=x", (1024 * 1024) + 1, HttpStatusCode.RequestEntityTooLarge)]
    [InlineData("/api/test/upload", "application/json", (1024 * 1024) + 1, HttpStatusCode.RequestEntityTooLarge)]
    [InlineData("/api/test/upload", "multipart/mixed; boundary=x", (1024 * 1024) + 1, HttpStatusCode.RequestEntityTooLarge)]
    [InlineData("/api/test/upload", "multipart/form-data; boundary=x", 51 * 1024 * 1024, HttpStatusCode.OK)]
    [InlineData("/api/test/upload", "multipart/form-data; boundary=x", (51 * 1024 * 1024) + 1, HttpStatusCode.RequestEntityTooLarge)]
    public async Task N11_upload_limit_needs_endpoint_opt_in_and_form_data(string path, string contentType, int size, HttpStatusCode expected)
    {
        using var content = new ByteArrayContent(new byte[size]);
        content.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);

        using var response = await _host.Client.PostAsync(new Uri(path, UriKind.Relative), content, Ct);

        if (expected == HttpStatusCode.OK)
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal($$"""{"length":{{size}}}""", await response.Content.ReadAsStringAsync(Ct));
        }
        else
        {
            await ProblemAssert.IsProblemAsync(response, expected, "payload-too-large");
        }

        ProblemAssert.HasNoStore(response);
    }

    [Fact]
    public async Task B005_body_without_content_length_fails_closed_with_411_when_the_server_cannot_limit_it()
    {
        // TestServer has no IHttpMaxRequestBodySizeFeature, so a chunked body could not be capped.
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/test/body", UriKind.Relative))
        {
            Content = new StreamContent(new MemoryStream(new byte[16])),
        };
        request.Headers.TransferEncodingChunked = true;

        using var response = await _host.Client.SendAsync(request, Ct);

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.LengthRequired, "bad-request");
        ProblemAssert.HasNoStore(response);
    }

    [Fact]
    public async Task N11_missing_per_request_body_limit_feature_is_logged_once()
    {
        // TestServer has no IHttpMaxRequestBodySizeFeature, so only Content-Length can be checked there.
        for (var i = 0; i < 2; i++)
        {
            using var response = await _host.Client.GetAsync(new Uri("/api/test/sample", UriKind.Relative), Ct);
        }

        Assert.Single(_host.Logs.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("request body limit", StringComparison.Ordinal));
    }
}
