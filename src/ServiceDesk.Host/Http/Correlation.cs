using System.Diagnostics;

namespace ServiceDesk.Host.Http;

/// <summary>
/// The request's correlation ID is its W3C trace ID (ARCHITECTURE §3.5). The same value is in the
/// <c>TraceId</c> log scope, the <c>traceId</c> of Problem Details and the <c>X-Correlation-Id</c> header.
/// </summary>
internal static class Correlation
{
    public const string HeaderName = "X-Correlation-Id";

    public static string IdFor(HttpContext context) =>
        Activity.Current is { } activity && activity.TraceId != default
            ? activity.TraceId.ToHexString()
            : context.TraceIdentifier;

    /// <summary>
    /// Ignores inbound <c>traceparent</c>/<c>baggage</c> so a client can't choose the trace ID; every
    /// request starts a new trace. Outbound propagation (HttpClient) uses its own static propagator.
    /// </summary>
    internal sealed class IgnoreInboundPropagator : DistributedContextPropagator
    {
        public override IReadOnlyCollection<string> Fields { get; } = [];

        public override void Inject(Activity? activity, object? carrier, PropagatorSetterCallback? setter)
        {
        }

        public override void ExtractTraceIdAndState(object? carrier, PropagatorGetterCallback? getter, out string? traceId, out string? traceState)
        {
            traceId = null;
            traceState = null;
        }

        public override IEnumerable<KeyValuePair<string, string?>>? ExtractBaggage(object? carrier, PropagatorGetterCallback? getter) => null;
    }
}
