using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.TestHost;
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

internal sealed record Sample(string? Name, SampleStatus Status, DateTimeOffset At);

/// <summary>
/// A test-only host with the same cross-cutting HTTP pipeline as Program (AddServiceDeskHttp /
/// UseServiceDeskHttp) plus endpoints that exist only here: one that throws, one per problem kind.
/// It runs in Development, where WebApplication adds the developer exception page.
/// </summary>
internal sealed class TestApiHost : IAsyncDisposable
{
    public const string LeakMarker = "SECRET-LEAK-MARKER-7f3a";
    public const string TestLogCategory = "ServiceDesk.TestEndpoint";

    public static readonly DateTimeOffset SampleTime = new(2026, 12, 13, 10, 15, 0, 123, TimeSpan.FromHours(1));

    private static readonly Action<ILogger, Exception?> _aboutToThrow =
        LoggerMessage.Define(LogLevel.Information, new EventId(1, "AboutToThrow"), "About to throw");

    private readonly WebApplication _app;

    private TestApiHost(WebApplication app, CapturingLoggerProvider logs)
    {
        _app = app;
        Logs = logs;
        Client = app.GetTestClient();
    }

    public HttpClient Client { get; }

    public CapturingLoggerProvider Logs { get; }

    public static async Task<TestApiHost> StartAsync()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseTestServer();
        var logs = new CapturingLoggerProvider();
        builder.Logging.ClearProviders().AddProvider(logs).SetMinimumLevel(LogLevel.Information);
        builder.Services.AddServiceDeskHttp();

        var app = builder.Build();
        app.UseServiceDeskHttp();

        var api = app.MapGroup("/api/test");
        api.MapGet("/throw", (ILoggerFactory loggers) =>
        {
            _aboutToThrow(loggers.CreateLogger(TestLogCategory), null);
            throw new InvalidOperationException(LeakMarker);
        });
        api.MapGet("/sample", () => TypedResults.Ok(new Sample(null, SampleStatus.InProgress, SampleTime)));
        api.MapPost("/sample", (Sample sample) => TypedResults.Ok(sample));
        api.MapGet("/invalid-transition", () => ApiProblem.Create(ProblemCodes.InvalidTransition, "A ticket needs an assignee first."));
        api.MapGet("/validation", () => ApiProblem.Validation(new Dictionary<string, string[]>
        {
            ["Title"] = ["Title must be 5–200 characters."],
            ["Attachments[1].FileName"] = ["File type .svg is not allowed."],
        }));
        api.MapGet("/server-problem", () => TypedResults.Problem(
            detail: LeakMarker, statusCode: 500, extensions: new Dictionary<string, object?> { ["exception"] = LeakMarker }));
        api.MapPost("/body", async (HttpRequest request, CancellationToken ct) =>
        {
            var buffer = new byte[81920];
            long length = 0;
            int read;
            while ((read = await request.Body.ReadAsync(buffer, ct)) > 0)
            {
                length += read;
            }

            return TypedResults.Ok(new { length });
        });

        await app.StartAsync();
        return new TestApiHost(app, logs);
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.DisposeAsync();
    }
}
