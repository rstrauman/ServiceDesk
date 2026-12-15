using System.Diagnostics.CodeAnalysis;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ServiceDesk.SharedKernel.Outbox;

/// <summary>
/// Base for handlers that dedupe through a unique constraint of their own (e.g. DATABASE §6
/// <c>SourceEventId</c>). A violation of <em>that</em> constraint means the event was already handled
/// on an earlier delivery, so it completes normally. Any other error, including a violation of a
/// different unique constraint, still fails the delivery and is retried.
/// </summary>
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "Name fixed by B-006 AC 1; not a .NET event delegate.")]
public abstract class IdempotentIntegrationEventHandler<TEvent> : IIntegrationEventHandler<TEvent>
    where TEvent : IIntegrationEvent
{
    private const int _duplicateKeyRow = 2601; // Unique index.
    private const int _uniqueConstraint = 2627; // UNIQUE / PRIMARY KEY constraint.

    /// <summary>Name of the consumer's dedupe unique index or constraint, as created in the database.</summary>
    protected abstract string DedupeConstraintName { get; }

    public async Task HandleAsync(Guid eventId, TEvent integrationEvent, CancellationToken cancellationToken)
    {
        try
        {
            await HandleOnceAsync(eventId, integrationEvent, cancellationToken);
        }
        catch (DbUpdateException ex) when (IsDedupeViolation(ex))
        {
            // Already handled by an earlier delivery (at-least-once, ARCHITECTURE §3.3).
        }
    }

    /// <summary>Does the work. Must write the dedupe row in the same <c>SaveChanges</c> as its other changes.</summary>
    protected abstract Task HandleOnceAsync(Guid eventId, TEvent integrationEvent, CancellationToken cancellationToken);

    private bool IsDedupeViolation(DbUpdateException ex) =>
        ex.InnerException is SqlException { Number: _duplicateKeyRow or _uniqueConstraint } sql
        && sql.Message.Contains($"'{DedupeConstraintName}'", StringComparison.Ordinal);
}
