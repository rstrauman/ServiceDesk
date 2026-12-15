using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ServiceDesk.SharedKernel.Outbox;

namespace ServiceDesk.Host.Outbox;

/// <summary>
/// Delivers integration events from every registered module outbox (ARCHITECTURE §3.2 – §3.3, D-040).
/// It runs a cycle at startup, when <see cref="OutboxSignal"/> is raised after a commit, when an
/// in-memory retry falls due, and on the fallback sweep; otherwise it does not touch the database.
/// <para>
/// Assumes a single instance (ARCHITECTURE §3.2). To scale out, wrap <see cref="RunCycleAsync"/> in an
/// <c>sp_getapplock</c> session lock; nothing else depends on being the only instance.
/// </para>
/// </summary>
internal sealed partial class OutboxDispatcher : BackgroundService
{
    internal static readonly TimeSpan MaxRetryDelay = TimeSpan.FromHours(1);
    internal static readonly TimeSpan ProcessedRetention = TimeSpan.FromDays(7); // DATABASE §7

    private readonly IServiceScopeFactory _scopes;
    private readonly OutboxSignal _signal;
    private readonly OutboxOptions _options;
    private readonly TimeProvider _time;
    private readonly ILogger<OutboxDispatcher> _logger;
    private readonly Type[] _outboxes;
    private readonly ILookup<string, IntegrationEventHandlerRegistration> _handlers;

    // Backoff lives in memory (no schema column for it): event ID -> earliest next attempt.
    // After a restart the map is empty, so failed events are simply retried sooner.
    private readonly Dictionary<Guid, DateTimeOffset> _retryAt = [];
    private long _waitingUntilTicks; // UTC ticks; 0 while working.
    private int _waits;

    public OutboxDispatcher(
        IServiceScopeFactory scopes,
        OutboxSignal signal,
        IOptions<OutboxOptions> options,
        TimeProvider time,
        ILogger<OutboxDispatcher> logger,
        IEnumerable<OutboxRegistration> outboxes,
        IEnumerable<IntegrationEventHandlerRegistration> handlers)
    {
        (_scopes, _signal, _options, _time, _logger) = (scopes, signal, options.Value, time, logger);
        _outboxes = [.. outboxes.Select(o => o.DbContextType).Distinct()];
        _handlers = handlers.ToLookup(h => h.EventType, StringComparer.Ordinal);
        if (_handlers.FirstOrDefault(g => g.Select(h => h.EventClrType).Distinct().Count() > 1) is { } clash)
        {
            throw new InvalidOperationException($"Event type '{clash.Key}' is declared by more than one CLR type.");
        }
    }

    /// <summary>While idle: when the dispatcher will next wake on its own (for tests and diagnostics).</summary>
    internal DateTimeOffset? WaitingUntil =>
        Interlocked.Read(ref _waitingUntilTicks) is var ticks and not 0 ? new DateTimeOffset(ticks, TimeSpan.Zero) : null;

    /// <summary>How many times the dispatcher has gone idle.</summary>
    internal int Waits => Volatile.Read(ref _waits);

    internal static TimeSpan Backoff(TimeSpan baseDelay, int attempts) =>
        TimeSpan.FromTicks(Math.Min(MaxRetryDelay.Ticks, baseDelay.Ticks * (1L << Math.Min(attempts - 1, 30))));

    /// <summary>Exception type names only: no message (may hold personal data) and no stack trace.</summary>
    internal static string DescribeFailure(Exception ex)
    {
        var names = new List<string>();
        for (var e = ex; e is not null; e = e.InnerException)
        {
            names.Add(e.GetType().FullName ?? e.GetType().Name);
        }

        var text = string.Join(" <- ", names);
        return text.Length <= OutboxEfExtensions.LastErrorMaxLength ? text : text[..OutboxEfExtensions.LastErrorMaxLength];
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_outboxes.Length == 0)
        {
            return; // No module publishes events: never touch the database.
        }

        await Task.Yield(); // Do not hold up host startup.
        var nextSweep = _time.GetUtcNow(); // The startup sweep.
        while (!stoppingToken.IsCancellationRequested)
        {
            var sweep = _time.GetUtcNow() >= nextSweep;
            if (sweep)
            {
                nextSweep = _time.GetUtcNow() + _options.SweepInterval;
            }

            await RunCycleAsync(sweep, stoppingToken);

            var wakeAt = _retryAt.Count == 0 ? nextSweep : new[] { nextSweep, _retryAt.Values.Min() }.Min();
            await WaitAsync(wakeAt, stoppingToken);
        }
    }

    private async Task RunCycleAsync(bool sweep, CancellationToken ct)
    {
        foreach (var dbContextType in _outboxes)
        {
            try
            {
                await DrainAsync(dbContextType, sweep, ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                LogCycleFailed(dbContextType.Name, ex); // e.g. database unreachable: the next wake retries.
            }
        }
    }

    private async Task DrainAsync(Type dbContextType, bool sweep, CancellationToken ct)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var outbox = ((DbContext)scope.ServiceProvider.GetRequiredService(dbContextType)).Set<OutboxMessage>();

        if (sweep)
        {
            var cutoff = (_time.GetUtcNow() - ProcessedRetention).UtcDateTime;
            await outbox.Where(m => m.ProcessedAt != null && m.ProcessedAt < cutoff).ExecuteDeleteAsync(ct);
        }

        int count;
        do
        {
            var now = _time.GetUtcNow();
            var backingOff = _retryAt.Where(r => r.Value > now).Select(r => r.Key).ToList();
            var batch = await outbox.AsNoTracking()
                .Where(m => m.ProcessedAt == null && m.Attempts < _options.MaxAttempts && !backingOff.Contains(m.Id))
                .OrderBy(m => m.OccurredAt).ThenBy(m => m.Id)
                .Take(_options.BatchSize)
                .Select(m => new { m.Id, m.Type, m.Payload, m.Attempts })
                .ToListAsync(ct);
            foreach (var m in batch)
            {
                await DeliverAsync(outbox, m.Id, m.Type, m.Payload, m.Attempts, ct);
            }

            count = batch.Count;
        }
        while (count == _options.BatchSize);
    }

    private async Task DeliverAsync(DbSet<OutboxMessage> outbox, Guid id, string type, string payload, int attempts, CancellationToken ct)
    {
        Exception? failure = null;
        try
        {
            foreach (var handler in _handlers[type])
            {
                await using var scope = _scopes.CreateAsyncScope();
                await handler.InvokeAsync(scope.ServiceProvider, id, payload, ct);
            }
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            failure = ex;
        }

        var row = outbox.Where(m => m.Id == id);
        if (failure is null)
        {
            DateTime? processedAt = _time.GetUtcNow().UtcDateTime;
            await row.ExecuteUpdateAsync(s => s.SetProperty(m => m.ProcessedAt, processedAt), ct);
            _retryAt.Remove(id);
            return;
        }

        var error = DescribeFailure(failure);
        await row.ExecuteUpdateAsync(s => s.SetProperty(m => m.Attempts, m => m.Attempts + 1).SetProperty(m => m.LastError, error), ct);
        attempts++;
        if (attempts >= _options.MaxAttempts)
        {
            _retryAt.Remove(id);
            LogGaveUp(id, type, attempts, error);
        }
        else
        {
            var retryAt = _time.GetUtcNow() + Backoff(_options.RetryBaseDelay, attempts);
            _retryAt[id] = retryAt;
            LogRetrying(id, type, attempts, retryAt, failure.GetType().FullName ?? failure.GetType().Name);
        }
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

    // Type name only: a handler's exception message could contain personal data (e.g. an email address).
    [LoggerMessage(1, LogLevel.Warning, "Outbox event {EventId} ({EventType}) failed attempt {Attempts} with {ErrorType}; retrying at {RetryAt}.")]
    private partial void LogRetrying(Guid eventId, string eventType, int attempts, DateTimeOffset retryAt, string errorType);

    [LoggerMessage(2, LogLevel.Error, "Outbox event {EventId} ({EventType}) failed {Attempts} attempts and will not be retried. Last error: {LastError}")]
    private partial void LogGaveUp(Guid eventId, string eventType, int attempts, string lastError);

    [LoggerMessage(3, LogLevel.Error, "Outbox dispatch cycle for {DbContext} failed.")]
    private partial void LogCycleFailed(string dbContext, Exception exception);
}
