using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ServiceDesk.Host.Http;

/// <summary>
/// Memoises a health check's result (healthy or not) for <see cref="Ttl"/>, so a flood of anonymous
/// <c>/health/ready</c> calls costs at most one database round trip per period. Concurrent misses share one call.
/// </summary>
internal sealed class CachedHealthCheck(IHealthCheck inner, TimeProvider time, TimeSpan ttl) : IHealthCheck, IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile Entry? _entry;

    public TimeSpan Ttl => ttl;

    public IHealthCheck Inner => inner;

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        if (TryGetFresh(out var cached))
        {
            return cached;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (TryGetFresh(out cached))
            {
                return cached;
            }

            var result = await inner.CheckHealthAsync(context, cancellationToken);
            _entry = new Entry(result, time.GetUtcNow() + ttl);
            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    private bool TryGetFresh(out HealthCheckResult result)
    {
        var entry = _entry;
        result = entry?.Result ?? default;
        return entry is not null && time.GetUtcNow() < entry.ExpiresAt;
    }

    private sealed record Entry(HealthCheckResult Result, DateTimeOffset ExpiresAt);
}
