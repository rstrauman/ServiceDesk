using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ServiceDesk.Host.Outbox;
using ServiceDesk.SharedKernel.Outbox;

namespace ServiceDesk.IntegrationTests.Outbox;

/// <summary>B-006 integration-event outbox against real SQL Server (ARCHITECTURE §3.2 – §3.3, DATABASE §7, D-040).</summary>
[Collection(OutboxCollectionDefinition.Name)]
public sealed class OutboxDispatcherTests(OutboxDatabase database) : IAsyncLifetime
{
    private static readonly DateTimeOffset _t0 = OutboxTestHost.Start;
    private static readonly TimeSpan _sweep = TimeSpan.FromMinutes(5);

    public async ValueTask InitializeAsync() => await database.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Outbox_table_matches_DATABASE_7()
    {
        await using var connection = new SqlConnection(database.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT c.name + ' ' + t.name + '(' + CAST(c.max_length AS varchar) + ',' + CAST(c.scale AS varchar) + ')' + IIF(c.is_nullable = 1, ' NULL', '')
            FROM sys.columns c JOIN sys.types t ON t.user_type_id = c.user_type_id
            WHERE c.object_id = OBJECT_ID('outbox_test.OutboxMessages') ORDER BY c.column_id;
            SELECT i.filter_definition FROM sys.indexes i JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
            WHERE i.object_id = OBJECT_ID('outbox_test.OutboxMessages') AND COL_NAME(ic.object_id, ic.column_id) = 'OccurredAt';
            """;
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var columns = new List<string>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            columns.Add(reader.GetString(0));
        }

        await reader.NextResultAsync(TestContext.Current.CancellationToken);
        Assert.True(await reader.ReadAsync(TestContext.Current.CancellationToken));
        var filter = reader.GetString(0);

        Assert.Equal(
            [
                "Id uniqueidentifier(16,0)",
                "Type varchar(200,0)",
                "Payload json(-1,0)",
                "OccurredAt datetime2(7,3)",
                "ProcessedAt datetime2(7,3) NULL",
                "Attempts int(4,0)",
                "LastError nvarchar(2000,0) NULL",
            ],
            columns);
        Assert.Equal("([ProcessedAt] IS NULL)", filter);
    }

    [Fact]
    public async Task Committed_SaveChanges_writes_event_with_change_and_delivers_it_once()
    {
        await using var host = await OutboxTestHost.StartAsync(database);
        await host.WaitUntilIdleAsync(1, _t0 + _sweep);

        var eventId = await host.CommitWidgetAsync("committed");

        await OutboxTestHost.EventuallyAsync(async () => (await host.RowAsync(eventId)).ProcessedAt is not null, () => "event processed");
        await host.WaitUntilIdleAsync(2, _t0 + _sweep);
        var delivery = Assert.Single(host.Deliveries.All);
        Assert.Equal(eventId, delivery.EventId);
        Assert.Equal(new WidgetCreated(0, "committed"), delivery.Event);
        var row = await host.RowAsync(eventId);
        Assert.Equal("outbox-test.widget-created", row.Type);
        Assert.Equal(_t0.UtcDateTime, row.ProcessedAt);
        Assert.Equal(DateTimeKind.Utc, row.OccurredAt.Kind);
        Assert.Equal(0, row.Attempts);
        Assert.Equal(1, await host.WithDbAsync(db => db.Widgets.CountAsync()));
        Assert.Equal(1, host.Signal.Count);
    }

    [Fact]
    public async Task Signal_wakes_delivery_after_explicit_commit_well_before_the_sweep()
    {
        await using var host = await OutboxTestHost.StartAsync(database);
        await host.WaitUntilIdleAsync(1, _t0 + _sweep);

        var eventId = await host.WithDbAsync(async db =>
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            db.Widgets.Add(new Widget { Name = "explicit" });
            var id = db.AddIntegrationEvent(new WidgetCreated(0, "explicit"), host.Time);
            await db.SaveChangesAsync();
            Assert.Equal(0, host.Signal.Count); // Not before the commit.
            await tx.CommitAsync();
            return id;
        });

        // The fake clock never moves, so only the signal can have triggered delivery.
        await OutboxTestHost.EventuallyAsync(() => Task.FromResult(host.Deliveries.All.Count == 1), () => "delivery");
        Assert.Equal(1, host.Signal.Count);
        Assert.Equal(_t0, host.Time.GetUtcNow());
        Assert.Equal(eventId, Assert.Single(host.Deliveries.All).EventId);
    }

    [Fact]
    public async Task Rolled_back_transaction_writes_nothing_delivers_nothing_and_raises_no_signal()
    {
        await using var host = await OutboxTestHost.StartAsync(database);
        await host.WaitUntilIdleAsync(1, _t0 + _sweep);

        await host.WithDbAsync(async db =>
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            db.Widgets.Add(new Widget { Name = "rolled-back" });
            db.AddIntegrationEvent(new WidgetCreated(0, "rolled-back"), host.Time);
            await db.SaveChangesAsync();
            await tx.RollbackAsync();
        });

        Assert.Equal(0, host.Signal.Count);
        Assert.Equal(0, await host.WithDbAsync(db => db.Outbox.CountAsync()));
        Assert.Equal(0, await host.WithDbAsync(db => db.Widgets.CountAsync()));

        // A later commit is delivered alone: the rolled-back event never existed.
        var sentinel = await host.CommitWidgetAsync("sentinel");
        await OutboxTestHost.EventuallyAsync(() => Task.FromResult(host.Deliveries.All.Count == 1), () => "sentinel delivery");
        await host.WaitUntilIdleAsync(2, _t0 + _sweep);
        Assert.Equal(sentinel, Assert.Single(host.Deliveries.All).EventId);
        Assert.Equal(1, host.Signal.Count);
    }

    [Fact]
    public async Task Failed_SaveChanges_writes_nothing_and_raises_no_signal()
    {
        await using var host = await OutboxTestHost.StartAsync(database);
        await host.WaitUntilIdleAsync(1, _t0 + _sweep);

        await host.WithDbAsync(async db =>
        {
            db.Widgets.Add(new Widget { Name = new string('x', 21) }); // Exceeds nvarchar(20).
            db.AddIntegrationEvent(new WidgetCreated(0, "too long"), host.Time);
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(TestContext.Current.CancellationToken));
        });

        Assert.Equal(0, host.Signal.Count);
        Assert.Equal(0, await host.WithDbAsync(db => db.Outbox.CountAsync()));
    }

    [Fact]
    public async Task Idle_dispatcher_queries_the_database_only_on_the_sweep_interval()
    {
        await using var host = await OutboxTestHost.StartAsync(database);

        // Startup sweep: purge + one pending-batch query.
        await OutboxTestHost.EventuallyAsync(() => Task.FromResult(host.Dispatcher.Waits >= 1), () => "startup sweep");
        var startupCommands = host.Commands.Count;
        Assert.Equal(2, startupCommands);

        // Five idle minutes in 30 s steps, letting the dispatcher catch up after each: no command at all.
        var idleUntil = _t0 + _sweep - TimeSpan.FromSeconds(1);
        while (host.Time.GetUtcNow() < idleUntil)
        {
            host.Time.Advance(TimeSpan.FromTicks(Math.Min(TimeSpan.FromSeconds(30).Ticks, (idleUntil - host.Time.GetUtcNow()).Ticks)));
            await host.WaitUntilCaughtUpAsync();
            Assert.Equal(startupCommands, host.Commands.Count);
        }

        host.Time.Advance(TimeSpan.FromSeconds(1)); // The sweep is due.
        await host.WaitUntilCaughtUpAsync();

        // Exactly one more sweep's commands, and the next wake is the next sweep.
        Assert.Equal(2 * startupCommands, host.Commands.Count);
        Assert.Equal(2, host.Dispatcher.Waits);
        Assert.Equal(_t0 + (2 * _sweep), host.Dispatcher.WaitingUntil);
    }

    [Fact]
    public async Task Failing_handler_retries_with_exponential_backoff_then_stops_at_max_attempts_and_logs_error()
    {
        await using var host = await OutboxTestHost.StartAsync(database, new()
        {
            ["Outbox:MaxAttempts"] = "3",
            ["Outbox:RetryBaseDelay"] = "00:00:10",
        });
        await host.WaitUntilIdleAsync(1, _t0 + _sweep);

        var eventId = await host.WithDbAsync(async db =>
        {
            var id = db.AddIntegrationEvent(new PoisonEvent("mailbox full"), host.Time);
            await db.SaveChangesAsync();
            return id;
        });

        await host.WaitUntilIdleAsync(2, _t0 + TimeSpan.FromSeconds(10)); // Attempt 1 failed: retry in 10 s.
        host.Time.Advance(TimeSpan.FromSeconds(9));
        Assert.Single(host.Deliveries.All); // Not retried before the backoff elapses.
        host.Time.Advance(TimeSpan.FromSeconds(1));
        await host.WaitUntilIdleAsync(3, _t0 + TimeSpan.FromSeconds(30)); // Attempt 2 failed: retry in 20 s.
        host.Time.Advance(TimeSpan.FromSeconds(20));
        await host.WaitUntilIdleAsync(4, _t0 + _sweep); // Attempt 3 = max: no more retries.

        Assert.Equal(
            [_t0, _t0 + TimeSpan.FromSeconds(10), _t0 + TimeSpan.FromSeconds(30)],
            host.Deliveries.Of<PoisonEvent>().Select(d => d.At));
        var row = await host.RowAsync(eventId);
        Assert.Equal(3, row.Attempts);
        Assert.Null(row.ProcessedAt);
        Assert.Equal("System.InvalidOperationException", row.LastError); // No message (personal data), no stack trace.
        var error = Assert.Single(host.Logs.Entries, e => e.Level == LogLevel.Error);
        Assert.Contains(eventId.ToString(), error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(PoisonHandler.PersonalData, error.Message, StringComparison.Ordinal);

        // The next sweep does not pick it up again. Advance exactly to the sweep so its timing is deterministic.
        host.Time.Advance(_sweep - TimeSpan.FromSeconds(30));
        await host.WaitUntilIdleAsync(5, _t0 + (2 * _sweep));
        Assert.Equal(3, host.Deliveries.Of<PoisonEvent>().Length);
    }

    [Fact]
    public async Task Poison_event_does_not_block_later_events()
    {
        await using var host = await OutboxTestHost.StartAsync(database, new() { ["Outbox:BatchSize"] = "1" });
        await host.WaitUntilIdleAsync(1, _t0 + _sweep);

        var (poison, first, second) = await host.WithDbAsync(async db =>
        {
            var p = db.AddIntegrationEvent(new PoisonEvent("oldest"), host.Time);
            host.Time.Advance(TimeSpan.FromMilliseconds(10)); // Dispatcher is idle; nothing is due.
            var a = db.AddIntegrationEvent(new WidgetCreated(1, "first"), host.Time);
            host.Time.Advance(TimeSpan.FromMilliseconds(10));
            var b = db.AddIntegrationEvent(new WidgetCreated(2, "second"), host.Time);
            await db.SaveChangesAsync();
            return (p, a, b);
        });

        await OutboxTestHost.EventuallyAsync(() => Task.FromResult(host.Deliveries.Of<WidgetCreated>().Length == 2), () => "both widgets delivered");
        Assert.Equal([poison, first, second], host.Deliveries.All.Select(d => d.EventId)); // Oldest first.
        Assert.NotNull((await host.RowAsync(first)).ProcessedAt);
        Assert.NotNull((await host.RowAsync(second)).ProcessedAt);
        Assert.Equal(1, (await host.RowAsync(poison)).Attempts);
    }

    [Fact]
    public async Task Duplicate_delivery_is_absorbed_by_the_idempotent_handler()
    {
        await using var host = await OutboxTestHost.StartAsync(database);
        await host.WaitUntilIdleAsync(1, _t0 + _sweep);
        var eventId = await host.WithDbAsync(async db =>
        {
            var id = db.AddIntegrationEvent(new ReceiptRequested("once"), host.Time);
            await db.SaveChangesAsync();
            return id;
        });
        await OutboxTestHost.EventuallyAsync(async () => (await host.RowAsync(eventId)).ProcessedAt is not null, () => "first delivery");
        await host.WaitUntilIdleAsync(2, _t0 + _sweep);

        // Simulate at-least-once redelivery, e.g. a crash after the handler ran but before ProcessedAt was saved.
        await host.WithDbAsync(db => db.Outbox.ExecuteUpdateAsync(s => s.SetProperty(m => m.ProcessedAt, (DateTime?)null)));
        host.Signal.Raise();

        await OutboxTestHost.EventuallyAsync(async () => (await host.RowAsync(eventId)).ProcessedAt is not null, () => "redelivery");
        Assert.Equal(2, host.Deliveries.Of<ReceiptRequested>().Length);
        Assert.Equal(1, await host.WithDbAsync(db => db.Receipts.CountAsync()));
        var row = await host.RowAsync(eventId);
        Assert.Equal(0, row.Attempts);
        Assert.Null(row.LastError);
    }

    [Fact]
    public async Task Idempotent_handler_still_fails_on_a_unique_violation_of_another_constraint()
    {
        await using var host = await OutboxTestHost.StartAsync(database);
        await host.WaitUntilIdleAsync(1, _t0 + _sweep);
        var (first, second) = await host.WithDbAsync(async db =>
        {
            var a = db.AddIntegrationEvent(new ReceiptRequested("same-tag"), host.Time);
            host.Time.Advance(TimeSpan.FromMilliseconds(10));
            var b = db.AddIntegrationEvent(new ReceiptRequested("same-tag"), host.Time);
            await db.SaveChangesAsync();
            return (a, b);
        });

        await OutboxTestHost.EventuallyAsync(async () => (await host.RowAsync(second)).Attempts == 1, () => "second event failed");
        Assert.NotNull((await host.RowAsync(first)).ProcessedAt);
        var row = await host.RowAsync(second);
        Assert.Null(row.ProcessedAt);
        Assert.StartsWith("Microsoft.EntityFrameworkCore.DbUpdateException <- Microsoft.Data.SqlClient.SqlException", row.LastError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sweep_purges_only_processed_rows_older_than_7_days()
    {
        var day = TimeSpan.FromDays(1);
        var expired = Guid.NewGuid();
        var expiresBeforeNextSweep = Guid.NewGuid();
        var recent = Guid.NewGuid();
        var oldButFailed = Guid.NewGuid();
        await InsertAsync(expired, processedAt: _t0 - (8 * day), attempts: 0);
        await InsertAsync(expiresBeforeNextSweep, processedAt: _t0 - (7 * day) + TimeSpan.FromMinutes(4), attempts: 0);
        await InsertAsync(recent, processedAt: _t0 - (6 * day), attempts: 0);
        await InsertAsync(oldButFailed, processedAt: null, attempts: 10);

        await using var host = await OutboxTestHost.StartAsync(database);
        await host.WaitUntilIdleAsync(1, _t0 + _sweep); // Startup sweep.
        Assert.Equal([oldButFailed, expiresBeforeNextSweep, recent], await RemainingAsync(host));

        host.Time.Advance(_sweep); // Periodic sweep: the 7-day boundary has now passed for one more row.
        await host.WaitUntilIdleAsync(2, _t0 + (2 * _sweep));
        Assert.Equal([oldButFailed, recent], await RemainingAsync(host));

        static Task<Guid[]> RemainingAsync(OutboxTestHost host) =>
            host.WithDbAsync(async db => (await db.Outbox.OrderBy(m => m.OccurredAt).Select(m => m.Id).ToListAsync()).ToArray());
    }

    private async Task InsertAsync(Guid id, DateTimeOffset? processedAt, int attempts)
    {
        await using var db = OutboxTestDbContext.Create(database.ConnectionString);
        var occurredAt = (processedAt ?? (_t0 - TimeSpan.FromDays(30))).UtcDateTime;
        var processed = processedAt?.UtcDateTime;
        const string payload = "{}";
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO outbox_test.OutboxMessages (Id, Type, Payload, OccurredAt, ProcessedAt, Attempts)
            VALUES ({id}, 'outbox-test.unhandled', {payload}, {occurredAt}, {processed}, {attempts})
            """);
    }
}
