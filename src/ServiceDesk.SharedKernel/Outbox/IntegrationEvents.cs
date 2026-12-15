using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace ServiceDesk.SharedKernel.Outbox;

/// <summary>
/// An integration event (ARCHITECTURE §3.3). Implementations are immutable records in the publishing
/// module's <c>Contracts</c> namespace and carry <see cref="IntegrationEventAttribute"/>.
/// </summary>
public interface IIntegrationEvent;

/// <summary>
/// The stable event-type name stored in <c>OutboxMessages.Type</c>, e.g. <c>ticketing.ticket-resolved</c>.
/// It is never derived from the CLR type name, so renaming or moving the class does not orphan stored rows.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class IntegrationEventAttribute(string type) : Attribute
{
    public string Type { get; } = type;
}

/// <summary>Handles one integration event type. Delivery is at least once, so handlers must be idempotent.</summary>
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "Name fixed by B-006 AC 1; not a .NET event delegate.")]
public interface IIntegrationEventHandler<in TEvent>
    where TEvent : IIntegrationEvent
{
    /// <param name="eventId">The outbox row ID: stable across redeliveries, so usable as a dedupe key.</param>
    Task HandleAsync(Guid eventId, TEvent integrationEvent, CancellationToken cancellationToken);
}

public static class IntegrationEventType
{
    public const int MaxLength = 200;

    private static readonly ConcurrentDictionary<Type, string> _names = new();

    /// <summary>The stable type name declared by <see cref="IntegrationEventAttribute"/>.</summary>
    public static string Of(Type eventType) => _names.GetOrAdd(eventType, static t =>
        t.GetCustomAttribute<IntegrationEventAttribute>()?.Type is { Length: > 0 and <= MaxLength } name
            ? name
            : throw new InvalidOperationException(
                $"{t.Name} needs [IntegrationEvent(\"<module>.<event>\")] with a name of 1-{MaxLength} characters."));
}
