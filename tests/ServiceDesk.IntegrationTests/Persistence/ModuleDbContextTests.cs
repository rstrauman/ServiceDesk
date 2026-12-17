using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.SqlServer.Infrastructure.Internal;
using Microsoft.Extensions.DependencyInjection;
using ServiceDesk.SharedKernel.Outbox;
using ServiceDesk.SharedKernel.Persistence;

namespace ServiceDesk.IntegrationTests.Persistence;

/// <summary>B-017 AC 1: a module DbContext registered with <c>AddModuleDbContext</c> gets the DATABASE §1 settings.</summary>
[Collection(PersistenceCollectionDefinition.Name)]
public sealed class ModuleDbContextTests(PersistenceDatabase database) : IAsyncLifetime
{
    private static readonly DateTimeOffset _now = new(2026, 12, 17, 9, 30, 15, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await database.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task B017_module_context_uses_SQL_Server_compatibility_170_and_history_in_its_own_schema()
    {
        await using var services = database.BuildServices();
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PlumbingDbContext>();

#pragma warning disable EF1001 // Internal EF Core API: the only place the configured options are visible.
        var sqlServer = db.GetService<IDbContextOptions>().FindExtension<SqlServerOptionsExtension>();
        Assert.NotNull(sqlServer);
        Assert.Equal(170, sqlServer.SqlServerCompatibilityLevel);
#pragma warning restore EF1001
        Assert.Equal(PlumbingDbContext.SchemaName, sqlServer.MigrationsHistoryTableSchema);
        Assert.Equal(HistoryRepository.DefaultTableName, sqlServer.MigrationsHistoryTableName);
        Assert.Equal(database.DatabaseName, db.Database.GetDbConnection().Database);
        Assert.Equal(PlumbingDbContext.SchemaName, db.Model.GetDefaultSchema());
        Assert.Contains(services.GetServices<ModuleDbContextRegistration>(), r => r == new ModuleDbContextRegistration(typeof(PlumbingDbContext), PlumbingDbContext.SchemaName));
    }

    [Fact]
    public async Task B017_DateTime_columns_are_datetime2_3_and_read_back_as_UTC()
    {
        await using var connection = new SqlConnection(database.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT STRING_AGG(c.name + ' ' + TYPE_NAME(c.user_type_id) + '(' + CAST(c.scale AS varchar) + ')', ',') WITHIN GROUP (ORDER BY c.name)
            FROM sys.columns c WHERE c.object_id = OBJECT_ID('plumbing_test.Stamps') AND c.name LIKE '%At'
            """;
        Assert.Equal("At datetime2(3),MaybeAt datetime2(3)", (string)(await command.ExecuteScalarAsync(Ct))!);

        await using var services = database.BuildServices();
        var at = DateTime.SpecifyKind(_now.UtcDateTime.AddTicks(1234), DateTimeKind.Unspecified);
        int id;
        await using (var scope = services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PlumbingDbContext>();
            var stamp = new Stamp { At = at, MaybeAt = at };
            db.Stamps.Add(stamp);
            await db.SaveChangesAsync(Ct);
            id = stamp.Id;
        }

        await using (var scope = services.CreateAsyncScope())
        {
            var read = await scope.ServiceProvider.GetRequiredService<PlumbingDbContext>().Stamps.AsNoTracking().SingleAsync(s => s.Id == id, Ct);
            Assert.Equal(DateTimeKind.Utc, read.At.Kind);
            Assert.Equal(DateTimeKind.Utc, read.MaybeAt!.Value.Kind);
            Assert.Equal(_now.UtcDateTime, read.At); // Millisecond precision: the extra ticks are dropped.
            Assert.Equal(_now.UtcDateTime, read.MaybeAt.Value);
        }
    }

    [Fact]
    public async Task B017_useOutbox_registers_the_outbox_and_signals_after_commit()
    {
        var signal = new SignalCounter();
        await using var services = database.BuildServices(signal);
        Assert.Contains(services.GetServices<OutboxRegistration>(), r => r.DbContextType == typeof(PlumbingDbContext));

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PlumbingDbContext>();
        db.Stamps.Add(new Stamp { At = _now.UtcDateTime });
        var eventId = db.AddIntegrationEvent(new Stamped(1), TimeProvider.System);
        await db.SaveChangesAsync(Ct);

        Assert.Equal(1, signal.Count);
        Assert.Equal(eventId, (await db.Outbox.AsNoTracking().SingleAsync(Ct)).Id);
    }
}
