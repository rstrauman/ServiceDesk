using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ServiceDesk.Notifications.Application;

/// <summary>
/// Email body retention (DATABASE §6, B-013, D-048): at startup and then every <c>Email:RetentionInterval</c> (default
/// daily) it nulls <c>TextBody</c> and <c>HtmlBody</c> of <c>Sent</c> and <c>Failed</c> messages older than
/// <c>Email:BodyRetention</c> (default 30 days; <c>SentAt</c> for sent rows, <c>CreatedAt</c> for failed rows) and keeps
/// the rows as delivery records. Secret bodies are already gone by then (D-047).
/// </summary>
internal sealed partial class EmailRetentionJob(
    IServiceScopeFactory scopes,
    IOptions<EmailOptions> options,
    TimeProvider time,
    ILogger<EmailRetentionJob> logger) : BackgroundService
{

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (EmailSender.IsDocumentGenerator() || !options.Value.JobsEnabled)
        {
            return;
        }

        await Task.Yield(); // Do not hold up host startup.
        while (!stoppingToken.IsCancellationRequested)
        {
            await RunOnceAsync(stoppingToken);
            await Task.Delay(options.Value.RetentionInterval, time, stoppingToken);
        }
    }

    internal async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var cutoff = (time.GetUtcNow() - options.Value.BodyRetention).UtcDateTime;
            var cleared = await scope.ServiceProvider.GetRequiredService<IEmailStore>().ClearOldBodiesAsync(cutoff, cancellationToken);
            LogCleared(cleared);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            LogFailed(SmtpErrorText.TypeNames(ex)); // The next run retries.
        }
    }

    [LoggerMessage(1, LogLevel.Information, "Email retention nulled the bodies of {Count} sent or failed message(s).")]
    private partial void LogCleared(int count);

    [LoggerMessage(2, LogLevel.Error, "Email retention failed with {ErrorType}; the next run retries.")]
    private partial void LogFailed(string errorType);
}
