using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ServiceDesk.SharedKernel.Outbox;

/// <summary>A row of <c>&lt;schema&gt;.OutboxMessages</c> (DATABASE §7). Its <see cref="Id"/> is the event ID.</summary>
public sealed class OutboxMessage
{
    private OutboxMessage(Guid id, string type, string payload, DateTime occurredAt)
    {
        Id = id;
        Type = type;
        Payload = payload;
        OccurredAt = occurredAt;
    }

    public Guid Id { get; private set; }

    public string Type { get; private set; }

    public string Payload { get; private set; }

    public DateTime OccurredAt { get; private set; }

    public DateTime? ProcessedAt { get; private set; }

    public int Attempts { get; private set; }

    public string? LastError { get; private set; }

    internal static OutboxMessage Create(IIntegrationEvent integrationEvent, TimeProvider time)
    {
        var now = time.GetUtcNow();
        return new OutboxMessage(
            Guid.CreateVersion7(now),
            IntegrationEventType.Of(integrationEvent.GetType()),
            JsonSerializer.Serialize(integrationEvent, integrationEvent.GetType(), JsonSerializerOptions.Web),
            now.UtcDateTime);
    }
}

public static class OutboxEfExtensions
{
    public const int LastErrorMaxLength = 1000;

    private static readonly ValueConverter<DateTime, DateTime> _utc =
        new(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

    private static readonly ValueConverter<DateTime?, DateTime?> _utcNullable =
        new(v => v, v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v);

    /// <summary>Maps <c>&lt;schema&gt;.OutboxMessages</c> for a module's DbContext. Call once from <c>OnModelCreating</c>.</summary>
    public static ModelBuilder AddOutbox(this ModelBuilder modelBuilder, string schema)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.Entity<OutboxMessage>(e =>
        {
            e.ToTable("OutboxMessages", schema);
            e.HasKey(m => m.Id);
            e.Property(m => m.Id).ValueGeneratedNever();
            e.Property(m => m.Type).HasMaxLength(IntegrationEventType.MaxLength).IsUnicode(false);
            e.Property(m => m.Payload).HasColumnType("json");
            e.Property(m => m.OccurredAt).HasColumnType("datetime2(3)").HasConversion(_utc);
            e.Property(m => m.ProcessedAt).HasColumnType("datetime2(3)").HasConversion(_utcNullable);
            e.Property(m => m.LastError).HasMaxLength(LastErrorMaxLength);
            e.HasIndex(m => m.OccurredAt).HasFilter("[ProcessedAt] IS NULL");
        });
        return modelBuilder;
    }

    /// <summary>
    /// Queues <paramref name="integrationEvent"/> in this context's outbox. It is written by the same
    /// <c>SaveChanges</c> (and transaction) as the state change, so it commits or rolls back with it.
    /// </summary>
    /// <returns>The event ID.</returns>
    public static Guid AddIntegrationEvent(this DbContext db, IIntegrationEvent integrationEvent, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(integrationEvent);
        ArgumentNullException.ThrowIfNull(time);
        var message = OutboxMessage.Create(integrationEvent, time);
        db.Set<OutboxMessage>().Add(message);
        return message.Id;
    }
}
