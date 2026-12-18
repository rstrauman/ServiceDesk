using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ServiceDesk.Notifications.Domain;

namespace ServiceDesk.Notifications.Application;

/// <summary>
/// The email sender job (ARCHITECTURE §3.2, D-040, B-013). It runs a cycle at startup, when <see cref="EmailSignal"/>
/// is raised after an email is queued, when a retry it scheduled falls due, and on the fallback sweep
/// (<c>Email:SweepInterval</c>), which also picks up retries scheduled before a restart. Otherwise it does not touch
/// the database (quiet when idle).
/// <para>
/// A cycle sends every pending message that is due, secrets (auth emails) first, one at a time, and saves each outcome
/// straight away. A connection-level failure (<see cref="EmailDeliveryException.ConnectionFailed"/>) ends the cycle
/// after recording that one attempt, so an unreachable or hanging server costs one timeout per wake, not one per
/// message (S-2). A message that can't be sent at all (no body) is marked failed, so it never stalls the queue (N-1).
/// <b>Delivery is at least once:</b> if the process stops after the SMTP server accepted a message but before the
/// outcome is saved, the message is still pending and is sent again.
/// </para>
/// <para>Assumes a single instance (ARCHITECTURE §3.2); to scale out, wrap a cycle in an <c>sp_getapplock</c>.</para>
/// </summary>
internal sealed partial class EmailSender : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly EmailSignal _signal;
    private readonly IEmailTransport _transport;
    private readonly Lazy<EmailOptions> _options;
    private readonly Lazy<EmailRetrySchedule> _schedule;
    private readonly TimeProvider _time;
    private readonly IHostEnvironment _environment;
    private readonly ILogger<EmailSender> _logger;

    // Retries scheduled by this process: message ID -> due time. Only used to wake up on time; the database is the truth.
    private readonly Dictionary<long, DateTimeOffset> _retryAt = [];
    private long _waitingUntilTicks; // UTC ticks; 0 while working.
    private int _waits;

    public EmailSender(
        IServiceScopeFactory scopes,
        EmailSignal signal,
        IEmailTransport transport,
        IOptions<EmailOptions> options,
        TimeProvider time,
        IHostEnvironment environment,
        ILogger<EmailSender> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        (_scopes, _signal, _transport, _time, _environment, _logger) = (scopes, signal, transport, time, environment, logger);

        // Read when the job runs, not when the host builds it: the OpenAPI export starts the host without configuration.
        _options = new Lazy<EmailOptions>(() => options.Value);
        _schedule = new Lazy<EmailRetrySchedule>(() => _options.Value.RetrySchedule());
    }

    /// <summary>While idle: when the sender will next wake on its own (for tests and diagnostics).</summary>
    internal DateTimeOffset? WaitingUntil =>
        Interlocked.Read(ref _waitingUntilTicks) is var ticks and not 0 ? new DateTimeOffset(ticks, TimeSpan.Zero) : null;

    /// <summary>How many times the sender has gone idle.</summary>
    internal int Waits => Volatile.Read(ref _waits);

    /// <summary>The build-time OpenAPI export starts the host without configuration; background jobs stay off there.</summary>
    internal static bool IsDocumentGenerator() => Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (IsDocumentGenerator())
        {
            return;
        }

        if (!_options.Value.JobsEnabled)
        {
            if (!_environment.IsDevelopment())
            {
                LogJobsDisabled(_environment.EnvironmentName); // No email is sent at all: make that visible.
            }

            return;
        }

        await Task.Yield(); // Do not hold up host startup.
        var nextSweep = _time.GetUtcNow(); // The startup sweep.
        while (!stoppingToken.IsCancellationRequested)
        {
            if (_time.GetUtcNow() >= nextSweep)
            {
                nextSweep = _time.GetUtcNow() + _options.Value.SweepInterval;
            }

            await RunCycleAsync(stoppingToken);

            var wakeAt = _retryAt.Count == 0 ? nextSweep : new[] { nextSweep, _retryAt.Values.Min() }.Min();
            await WaitAsync(wakeAt, stoppingToken);
        }
    }

    internal async Task RunCycleAsync(CancellationToken cancellationToken)
    {
        try
        {
            var more = true;
            while (more)
            {
                await using var scope = _scopes.CreateAsyncScope();
                var store = scope.ServiceProvider.GetRequiredService<IEmailStore>();
                var batch = await store.GetDueAsync(_time.GetUtcNow().UtcDateTime, _options.Value.BatchSize, cancellationToken);
                more = batch.Count == _options.Value.BatchSize;
                foreach (var message in batch)
                {
                    if (await SendAsync(store, message, cancellationToken) == Outcome.EndCycle)
                    {
                        more = false;
                        break;
                    }
                }
            }
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            LogCycleFailed(SmtpErrorText.TypeNames(ex)); // e.g. the database is unreachable: the next wake retries.
        }

        // Anything still listed as due was not found pending (sent or changed elsewhere): don't spin on it.
        var now = _time.GetUtcNow();
        foreach (var id in _retryAt.Where(r => r.Value <= now).Select(r => r.Key).ToList())
        {
            _retryAt.Remove(id);
        }
    }

    private async Task<Outcome> SendAsync(IEmailStore store, EmailMessage message, CancellationToken cancellationToken)
    {
        if (message.TextBody is null || message.HtmlBody is null)
        {
            // A poison row (N-1): fail it at once instead of tripping over it on every cycle.
            return await RecordAsync(store, message, () => message.MarkUndeliverable("The email has no body."), () =>
            {
                LogUndeliverable(message.Id, message.Template);
                return Outcome.Next;
            });
        }

        Exception? failure = null;
        try
        {
            await _transport.SendAsync(new OutgoingEmail(message.ToAddress, message.Subject, message.TextBody, message.HtmlBody), cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            failure = ex;
        }

        var now = _time.GetUtcNow();
        if (failure is null)
        {
            // Saved without cancellation (in RecordAsync): the server has accepted the message, so record it if at all possible.
            return await RecordAsync(store, message, () => message.MarkSent(now.UtcDateTime), () =>
            {
                _retryAt.Remove(message.Id);
                return Outcome.Next;
            });
        }

        // N-2: for a secret, a server reply could quote the token link; keep type names and the status code only.
        var error = message.ContainsSecret ? SmtpErrorText.DescribeSecret(failure) : SmtpErrorText.Describe(failure, _options.Value.Smtp);
        var finallyFailed = false;
        return await RecordAsync(
            store,
            message,
            () => finallyFailed = message.RecordFailedAttempt(error, now.UtcDateTime, _schedule.Value, _options.Value.MaxAttempts),
            () =>
            {
                var errorType = SmtpErrorText.TypeNames(failure);
                if (finallyFailed)
                {
                    _retryAt.Remove(message.Id);
                    LogGaveUp(message.Id, message.Template, message.Attempts, errorType);
                }
                else
                {
                    var retryAt = new DateTimeOffset(message.NextAttemptAt, TimeSpan.Zero);
                    _retryAt[message.Id] = retryAt;
                    LogRetrying(message.Id, message.Template, message.Attempts, retryAt, errorType);
                }

                return failure is EmailDeliveryException { ConnectionFailed: true } ? Outcome.EndCycle : Outcome.Next;
            });
    }

    /// <summary>
    /// Applies a state change and saves it. A change the domain refuses is logged and skipped, and ends the cycle, so
    /// one bad row can't abort the batch or be fetched again in a loop (N-1). A save failure (e.g. the database is
    /// down) ends the cycle through the caller.
    /// </summary>
    private async Task<Outcome> RecordAsync(IEmailStore store, EmailMessage message, Action change, Func<Outcome> after)
    {
        try
        {
            change();
        }
        catch (InvalidOperationException ex)
        {
            LogSkipped(message.Id, SmtpErrorText.TypeNames(ex));
            return Outcome.EndCycle;
        }

        await store.SaveChangesAsync(CancellationToken.None);
        return after();
    }

    private async Task WaitAsync(DateTimeOffset until, CancellationToken stoppingToken)
    {
        var delay = until - _time.GetUtcNow();
        if (delay <= TimeSpan.Zero)
        {
            return;
        }

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        var signalled = _signal.WaitAsync(cts.Token);
        var timeout = Task.Delay(delay, _time, cts.Token);
        Interlocked.Exchange(ref _waitingUntilTicks, until.UtcTicks); // Published after the timer exists, so a test advancing the clock cannot miss it.
        Interlocked.Increment(ref _waits);
        try
        {
            await Task.WhenAny(signalled, timeout);
        }
        finally
        {
            Interlocked.Exchange(ref _waitingUntilTicks, 0);
            await cts.CancelAsync();
        }
    }

    // Logs carry the message ID, template and exception type names only: never an address, a body or a server reply.
    [LoggerMessage(1, LogLevel.Information, "Email {EmailId} ({Template}) failed attempt {Attempts} with {ErrorType}; retrying at {RetryAt}.")]
    private partial void LogRetrying(long emailId, string template, int attempts, DateTimeOffset retryAt, string errorType);

    [LoggerMessage(2, LogLevel.Warning, "Email {EmailId} ({Template}) failed {Attempts} attempts and is marked Failed. Last error type: {ErrorType}.")]
    private partial void LogGaveUp(long emailId, string template, int attempts, string errorType);

    [LoggerMessage(3, LogLevel.Error, "Email sender cycle failed with {ErrorType}; the next sweep or signal retries.")]
    private partial void LogCycleFailed(string errorType);

    [LoggerMessage(4, LogLevel.Warning, "Email {EmailId} ({Template}) has no body and is marked Failed without an attempt.")]
    private partial void LogUndeliverable(long emailId, string template);

    [LoggerMessage(5, LogLevel.Error, "Email {EmailId} could not be updated ({ErrorType}); skipped until the next cycle.")]
    private partial void LogSkipped(long emailId, string errorType);

    [LoggerMessage(6, LogLevel.Warning, "Email:JobsEnabled is false in {Environment}: no email will be sent and no email bodies will be cleared.")]
    private partial void LogJobsDisabled(string environment);

    private enum Outcome
    {
        Next,
        EndCycle,
    }
}
