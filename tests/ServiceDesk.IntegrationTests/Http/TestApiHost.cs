using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ServiceDesk.Host.Http;
using ServiceDesk.SharedKernel.Http;

namespace ServiceDesk.IntegrationTests.Http;

public enum SampleStatus
{
    InProgress,
    OnRequester,
}

internal sealed record BodyLength(long Length);

internal sealed class SimulatedAuthMetadata;

/// <summary>Throws while routing matches, to prove routing runs inside the exception handler.</summary>
internal sealed class ThrowingRouteConstraint : IRouteConstraint
{
    public bool Match(HttpContext? httpContext, IRouter? route, string routeKey, RouteValueDictionary values, RouteDirection routeDirection) =>
        throw new InvalidOperationException(TestApiHost.LeakMarker);
}

internal sealed record Sample(string? Name, SampleStatus Status, DateTimeOffset At);

internal sealed record Count(int Value);

/// <summary>
/// A test-only host with the same cross-cutting HTTP pipeline as Program (AddServiceDeskHttp /
/// UseServiceDeskHttp) plus endpoints that exist only here: one that throws, one per problem kind.
/// It runs in Development, where WebApplication adds the developer exception page.
/// </summary>
internal sealed class TestApiHost : IAsyncDisposable
{
    public const string LeakMarker = "SECRET-LEAK-MARKER-7f3a";
    public const string TestLogCategory = "ServiceDesk.TestEndpoint";
    public const string AuthenticatedHeader = "X-Test-Authenticated";

    public static readonly DateTimeOffset SampleTime = new(2026, 12, 13, 10, 15, 0, 123, TimeSpan.FromHours(1));

    private static readonly Action<ILogger, Exception?> _aboutToThrow =
        LoggerMessage.Define(LogLevel.Information, new EventId(1, "AboutToThrow"), "About to throw");

    private readonly WebApplication _app;

    private TestApiHost(WebApplication app, CapturingLoggerProvider logs, HttpClient client, HttpClient rawClient)
    {
        _app = app;
        Logs = logs;
        Client = client;
        RawClient = rawClient;
    }

    /// <summary>Sends unsafe requests with a valid XSRF token, as the SPA does.</summary>
    public HttpClient Client { get; }

    /// <summary>Sends exactly what the test builds: no XSRF token unless the test adds one.</summary>
    public HttpClient RawClient { get; }

    public IServiceProvider Services => _app.Services;

    public CapturingLoggerProvider Logs { get; }

    /// <param name="kestrel">Listen on a real loopback socket (Kestrel) instead of the in-memory TestServer.</param>
    /// <param name="removeServerBodyCap">Lift Kestrel's server-wide 1 MB cap so only the per-request limit applies.</param>
    /// <param name="mapExtra">Maps extra test endpoints under <c>/api/test</c>.</param>
    /// <param name="configuration">Extra configuration values.</param>
    public static async Task<TestApiHost> StartAsync(
        bool kestrel = false,
        bool removeServerBodyCap = false,
        Action<RouteGroupBuilder>? mapExtra = null,
        IReadOnlyDictionary<string, string?>? configuration = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        if (configuration is not null)
        {
            builder.Configuration.AddInMemoryCollection(configuration);
        }

        if (kestrel)
        {
            builder.WebHost.UseUrls("http://127.0.0.1:0");
        }
        else
        {
            builder.WebHost.UseTestServer();
        }

        var logs = new CapturingLoggerProvider();
        builder.Logging.ClearProviders().AddProvider(logs).SetMinimumLevel(LogLevel.Information);
        builder.Services.AddServiceDeskHttp();
        builder.Services.Configure<RouteOptions>(o => o.SetParameterPolicy<ThrowingRouteConstraint>("throws"));
        if (removeServerBodyCap)
        {
            builder.Services.Configure<KestrelServerOptions>(o => o.Limits.MaxRequestBodySize = null);
        }

        var app = builder.Build();
        app.UseServiceDeskHttp();

        // Stands in for B-005/B-012 auth: a short-circuit after routing, decided by endpoint metadata,
        // and a signed-in principal when the request carries the test header.
        app.Use((context, next) =>
        {
            if (context.Request.Headers.ContainsKey(AuthenticatedHeader))
            {
                context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "agent")], "Test"));
            }

            if (context.GetEndpoint()?.Metadata.GetMetadata<SimulatedAuthMetadata>() is not null)
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            }

            return next(context);
        });

        var api = app.MapGroup("/api/test");
        api.MapGet("/throw", (ILoggerFactory loggers) =>
        {
            _aboutToThrow(loggers.CreateLogger(TestLogCategory), null);
            throw new InvalidOperationException(LeakMarker);
        });
        api.MapGet("/sample", () => TypedResults.Ok(new Sample(null, SampleStatus.InProgress, SampleTime)));
        api.MapPost("/sample", (Sample sample) => TypedResults.Ok(sample));
        api.MapPost("/count", (Count count) => TypedResults.Ok(count));
        api.MapGet("/invalid-transition", () => ApiProblem.Create(ProblemCodes.InvalidTransition, "A ticket needs an assignee first."));
        api.MapGet("/validation", () => ApiProblem.Validation(new Dictionary<string, string[]>
        {
            ["Title"] = ["Title must be 5–200 characters."],
            ["Attachments[1].FileName"] = ["File type .svg is not allowed."],
        }));
        api.MapGet("/server-problem", () => TypedResults.Problem(
            detail: LeakMarker, statusCode: 500, extensions: new Dictionary<string, object?> { ["exception"] = LeakMarker }));
        api.MapGet("/routing-throws/{id:throws}", (string id) => TypedResults.Ok(id));
        api.MapPost("/body", ReadBodyAsync);
        api.MapPost("/upload", ReadBodyAsync).WithUploadLimit();
        api.MapGet("/secure", () => TypedResults.Ok()).WithMetadata(new SimulatedAuthMetadata());
        api.MapMethods("/logo", ["GET", "HEAD", "POST"], () => TypedResults.Bytes([1, 2, 3], "image/png"))
            .AllowPublicCaching(TimeSpan.FromMinutes(5));
        api.MapGet("/logo-with-cookie", (HttpResponse response) =>
        {
            response.Cookies.Append("session", "renewed");
            return TypedResults.Bytes([1, 2, 3], "image/png");
        }).AllowPublicCaching(TimeSpan.FromMinutes(5));
        api.MapGet("/logo-private", (HttpResponse response) =>
        {
            response.Headers.CacheControl = "no-cache, no-store";
            return TypedResults.Bytes([1, 2, 3], "image/png");
        }).AllowPublicCaching(TimeSpan.FromMinutes(5));
        api.MapGet("/logo-missing", () => TypedResults.NotFound()).AllowPublicCaching(TimeSpan.FromMinutes(5));

        mapExtra?.Invoke(api);

        await app.StartAsync();
        if (kestrel)
        {
            var address = new Uri(app.Urls.First());
            return new TestApiHost(
                app,
                logs,
                new HttpClient(new XsrfHandler(new HttpClientHandler { UseCookies = false })) { BaseAddress = address },
                new HttpClient { BaseAddress = address });
        }

        var server = app.GetTestServer();
        return new TestApiHost(app, logs, new HttpClient(new XsrfHandler(server.CreateHandler())) { BaseAddress = server.BaseAddress }, app.GetTestClient());
    }

    private static async Task<Ok<BodyLength>> ReadBodyAsync(HttpRequest request, CancellationToken ct)
    {
        var buffer = new byte[81920];
        long length = 0;
        int read;
        while ((read = await request.Body.ReadAsync(buffer, ct)) > 0)
        {
            length += read;
        }

        return TypedResults.Ok(new BodyLength(length));
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        RawClient.Dispose();
        await _app.DisposeAsync();
    }
}
