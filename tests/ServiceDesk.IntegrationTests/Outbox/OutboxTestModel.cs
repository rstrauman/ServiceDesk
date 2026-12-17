using System.Collections.Concurrent;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using ServiceDesk.IntegrationTests.Sql;
using ServiceDesk.SharedKernel.Outbox;

namespace ServiceDesk.IntegrationTests.Outbox;

internal sealed class Widget
{
    public int Id { get; set; }

    public required string Name { get; set; }
}

/// <summary>A consumer-side row with a dedupe key, like DATABASE §6 <c>EmailMessages.SourceEventId</c>.</summary>
internal sealed class Receipt
{
    public int Id { get; set; }

    public Guid SourceEventId { get; set; }

    public required string Tag { get; set; }
}

/// <summary>Test-only DbContext in its own schema, opted in to the outbox like a module would be.</summary>
internal sealed class OutboxTestDbContext(DbContextOptions<OutboxTestDbContext> options) : DbContext(options)
{
    public const string Schema = "outbox_test";
    public const string DedupeIndex = "UX_Receipts_SourceEventId";

    public DbSet<Widget> Widgets => Set<Widget>();

    public DbSet<Receipt> Receipts => Set<Receipt>();

    public DbSet<OutboxMessage> Outbox => Set<OutboxMessage>();

    /// <summary>SQL Server with compatibility level 170, so <c>json</c> is the native type (DATABASE §1).</summary>
    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseSqlServer(connectionString, sql => sql.UseCompatibilityLevel(170));

    public static OutboxTestDbContext Create(string connectionString)
    {
        var options = new DbContextOptionsBuilder<OutboxTestDbContext>();
        Configure(options, connectionString);
        return new OutboxTestDbContext(options.Options);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<Widget>(e =>
        {
            e.ToTable("Widgets");
            e.Property(w => w.Name).HasMaxLength(20);
        });
        modelBuilder.Entity<Receipt>(e =>
        {
            e.ToTable("Receipts");
            e.Property(r => r.Tag).HasMaxLength(20);
            e.HasIndex(r => r.SourceEventId).IsUnique().HasDatabaseName(DedupeIndex);
            e.HasIndex(r => r.Tag).IsUnique().HasDatabaseName("UX_Receipts_Tag"); // A business constraint, not the dedupe one.
        });
        modelBuilder.AddOutbox(Schema);
    }
}

/// <summary>One database for the outbox test collection.</summary>
public sealed class OutboxDatabase : SqlServerTestDatabase
{
    protected override string[] Schemas => [OutboxTestDbContext.Schema];

    protected override async Task CreateSchemaAsync(CancellationToken cancellationToken)
    {
        await using var db = OutboxTestDbContext.Create(ConnectionString);
        await db.GetService<IRelationalDatabaseCreator>().CreateTablesAsync(cancellationToken);
    }
}

[CollectionDefinition(Name)]
public sealed class OutboxCollectionDefinition : ICollectionFixture<OutboxDatabase>
{
    public const string Name = "Outbox";
}

[IntegrationEvent("outbox-test.widget-created")]
internal sealed record WidgetCreated(int WidgetId, string Name) : IIntegrationEvent;

[IntegrationEvent("outbox-test.poison")]
internal sealed record PoisonEvent(string Reason) : IIntegrationEvent;

[IntegrationEvent("outbox-test.receipt-requested")]
internal sealed record ReceiptRequested(string Tag) : IIntegrationEvent;

internal sealed record Delivery(Guid EventId, object Event, DateTimeOffset At);

/// <summary>Every handler invocation, with the fake clock's time.</summary>
internal sealed class DeliveryLog
{
    public ConcurrentQueue<Delivery> All { get; } = new();

    public Delivery[] Of<T>() => [.. All.Where(d => d.Event is T)];
}

internal sealed class WidgetCreatedHandler(DeliveryLog log, TimeProvider time) : IIntegrationEventHandler<WidgetCreated>
{
    public Task HandleAsync(Guid eventId, WidgetCreated integrationEvent, CancellationToken cancellationToken)
    {
        log.All.Enqueue(new Delivery(eventId, integrationEvent, time.GetUtcNow()));
        return Task.CompletedTask;
    }
}

internal sealed class PoisonHandler(DeliveryLog log, TimeProvider time) : IIntegrationEventHandler<PoisonEvent>
{
    public const string PersonalData = "alice@example.com";

    public Task HandleAsync(Guid eventId, PoisonEvent integrationEvent, CancellationToken cancellationToken)
    {
        log.All.Enqueue(new Delivery(eventId, integrationEvent, time.GetUtcNow()));
        throw new InvalidOperationException($"SMTP rejected {PersonalData}: {integrationEvent.Reason}");
    }
}

internal sealed class ReceiptHandler(OutboxTestDbContext db, DeliveryLog log, TimeProvider time) : IdempotentIntegrationEventHandler<ReceiptRequested>
{
    protected override string DedupeConstraintName => OutboxTestDbContext.DedupeIndex;

    protected override async Task HandleOnceAsync(Guid eventId, ReceiptRequested integrationEvent, CancellationToken cancellationToken)
    {
        log.All.Enqueue(new Delivery(eventId, integrationEvent, time.GetUtcNow()));
        db.Receipts.Add(new Receipt { SourceEventId = eventId, Tag = integrationEvent.Tag });
        await db.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>Wraps the Host's signal to count raises.</summary>
internal sealed class CountingSignal(IOutboxSignal inner) : IOutboxSignal
{
    private int _count;

    public int Count => Volatile.Read(ref _count);

    public void Raise()
    {
        Interlocked.Increment(ref _count);
        inner.Raise();
    }
}

/// <summary>Counts every SQL command sent by the test DbContexts (dispatcher, handlers and test code).</summary>
internal sealed class CommandCounter : DbCommandInterceptor
{
    private int _count;

    public int Count => Volatile.Read(ref _count);

    public override InterceptionResult<DbDataReader> ReaderExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result)
    {
        Interlocked.Increment(ref _count);
        return result;
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _count);
        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<int> NonQueryExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result)
    {
        Interlocked.Increment(ref _count);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _count);
        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<object> ScalarExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<object> result)
    {
        Interlocked.Increment(ref _count);
        return result;
    }

    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<object> result,
        CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _count);
        return ValueTask.FromResult(result);
    }
}
