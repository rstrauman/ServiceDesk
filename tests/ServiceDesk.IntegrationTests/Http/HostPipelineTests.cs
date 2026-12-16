using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ServiceDesk.IntegrationTests.Http;

/// <summary>N-11 / API_CONTRACTS §1.1, §1.3 through the real Program (Development environment).</summary>
public sealed class HostPipelineTests(ServiceDeskFactory factory) : IClassFixture<ServiceDeskFactory>
{
    private const int _oneMegabyte = 1024 * 1024;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task N11_unknown_api_route_returns_404_problem()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/api/does-not-exist", UriKind.Relative), Ct);

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.NotFound, "not-found");
        ProblemAssert.HasNoStore(response);
    }

    [Fact]
    public async Task N11_unhandled_exception_in_development_does_not_use_the_developer_exception_page()
    {
        const string marker = "SECRET-OPENAPI-MARKER-91c2";
        using var throwing = factory.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
            s.ConfigureAll<OpenApiOptions>(o => o.AddDocumentTransformer((_, _, _) => throw new InvalidOperationException(marker)))));
        using var client = throwing.CreateClient();
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html"));

        using var response = await client.GetAsync(new Uri("/openapi/v1.json", UriKind.Relative), Ct);

        var body = await ProblemAssert.IsProblemAsync(response, HttpStatusCode.InternalServerError, "server-error");
        Assert.DoesNotContain(marker, body.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain("InvalidOperationException", body.GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task N11_correlation_id_ignores_client_supplied_trace_headers()
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/api/does-not-exist", UriKind.Relative));
        request.Headers.Add("traceparent", "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01");
        request.Headers.Add("X-Correlation-Id", "client-chosen");

        using var response = await client.SendAsync(request, Ct);

        var body = await ProblemAssert.IsProblemAsync(response, HttpStatusCode.NotFound, "not-found");
        Assert.NotEqual("0af7651916cd43dd8448eb211c80319c", body.GetProperty("traceId").GetString());
    }

    [Fact]
    public async Task N11_correlation_header_is_on_non_api_responses_too()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/openapi/v1.json", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Matches("^[0-9a-f]{32}$", Assert.Single(response.Headers.GetValues("X-Correlation-Id")));
    }

    [Theory]
    [InlineData("application/json", _oneMegabyte, HttpStatusCode.NotFound)]
    [InlineData("application/json", _oneMegabyte + 1, HttpStatusCode.RequestEntityTooLarge)]
    [InlineData("multipart/form-data; boundary=x", _oneMegabyte + 1, HttpStatusCode.RequestEntityTooLarge)]
    public async Task N11_api_request_body_limits(string contentType, int size, HttpStatusCode expected)
    {
        using var client = factory.CreateDefaultClient(new XsrfHandler());
        using var content = new ByteArrayContent(new byte[size]);
        content.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);

        // No /api endpoint takes a body yet: a body within the limit reaches routing (404), one over it is 413.
        // Multipart gets no more than 1 MB unless the endpoint opts in (ApiPipelineTests).
        using var response = await client.PostAsync(new Uri("/api/does-not-exist", UriKind.Relative), content, Ct);

        var code = expected == HttpStatusCode.NotFound ? "not-found" : "payload-too-large";
        await ProblemAssert.IsProblemAsync(response, expected, code);
        ProblemAssert.HasNoStore(response);
    }

    [Fact]
    public void N11_kestrel_server_wide_body_limit_is_1_MB() =>
        Assert.Equal(
            _oneMegabyte,
            factory.Services.GetRequiredService<IOptions<KestrelServerOptions>>().Value.Limits.MaxRequestBodySize);
}
