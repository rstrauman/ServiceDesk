using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ServiceDesk.Identity.Application;

/// <summary>Settings under <c>Identity</c>.</summary>
internal sealed class IdentityJobOptions
{
    public const string SectionName = "Identity";

    /// <summary>The daily cleanup of expired sessions. Off for test hosts, so they never touch a developer database.</summary>
    public bool SessionCleanupEnabled { get; set; } = true;
}

/// <summary>
/// Deletes expired <c>identity.Sessions</c> rows (D-052) at startup and then once a day. Logs only when it deleted
/// something or failed.
/// </summary>
internal sealed partial class SessionCleanupJob(
    IServiceScopeFactory scopes,
    IOptions<IdentityJobOptions> options,
    TimeProvider time,
    ILogger<SessionCleanupJob> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromDays(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.SessionCleanupEnabled)
        {
            return;
        }

        await Task.Yield(); // Do not hold up host startup.
        while (!stoppingToken.IsCancellationRequested)
        {
            await RunOnceAsync(stoppingToken);
            await Task.Delay(Interval, time, stoppingToken);
        }
    }

    internal async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var deleted = await scope.ServiceProvider.GetRequiredService<IUserSessions>().DeleteExpiredAsync(cancellationToken);
            if (deleted > 0)
            {
                LogDeleted(deleted);
            }

            return deleted;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            LogFailed(ex.GetType().Name); // Type name only; the next run retries.
            return 0;
        }
    }

    [LoggerMessage(1, LogLevel.Information, "Session cleanup deleted {Count} expired session(s).")]
    private partial void LogDeleted(int count);

    [LoggerMessage(2, LogLevel.Error, "Session cleanup failed with {ErrorType}; the next run retries.")]
    private partial void LogFailed(string errorType);
}
