using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ServiceDesk.Host.Outbox;
using ServiceDesk.Host.Persistence;
using ServiceDesk.IntegrationTests.Seeding;
using ServiceDesk.IntegrationTests.Sql;
using ServiceDesk.SharedKernel.Outbox;
using ServiceDesk.SharedKernel.Persistence;
using ServiceDesk.SharedKernel.Seeding;

namespace ServiceDesk.IntegrationTests.Persistence;

internal sealed class Stamp
{
    public int Id { get; set; }

    public DateTime At { get; set; }

    public DateTime? MaybeAt { get; set; }
}

/// <summary>A test-only module DbContext, registered the way a module registers its own (<c>AddModuleDbContext</c>).</summary>
internal sealed class PlumbingDbContext(DbContextOptions<PlumbingDbContext> options) : ModuleDbContext(options, SchemaName)
{
    public const string SchemaName = "plumbing_test";

    public DbSet<Stamp> Stamps => Set<Stamp>();

    public DbSet<OutboxMessage> Outbox => Set<OutboxMessage>();

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Stamp>().ToTable("Stamps");
        modelBuilder.AddOutbox(Schema);
    }
}

[IntegrationEvent("plumbing-test.stamped")]
internal sealed record Stamped(int StampId) : IIntegrationEvent;

/// <summary>Counts commit signals.</summary>
internal sealed class SignalCounter : IOutboxSignal
{
    private int _count;

    public int Count => Volatile.Read(ref _count);

    public void Raise() => Interlocked.Increment(ref _count);
}

/// <summary>One migrated database with the plumbing test tables.</summary>
public sealed class PersistenceDatabase : SqlServerTestDatabase
{
    protected override string[] Schemas => [PlumbingDbContext.SchemaName];

    /// <summary>The Host's persistence plumbing with only <see cref="PlumbingDbContext"/> (outbox on) as a module.</summary>
    internal ServiceProvider BuildServices(SignalCounter? signal = null)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:ServiceDesk"] = ConnectionString })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddOutboxDispatcher(configuration);
        services.AddSingleton<IOutboxSignal>(signal ?? new SignalCounter());
        services.AddServiceDeskDatabase(configuration);
        services.AddModuleDbContext<PlumbingDbContext>(PlumbingDbContext.SchemaName, useOutbox: true);
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    protected override async Task CreateSchemaAsync(CancellationToken cancellationToken)
    {
        await using var services = BuildServices();
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PlumbingDbContext>();
        await db.GetService<IRelationalDatabaseCreator>().CreateTablesAsync(cancellationToken);
    }
}

[CollectionDefinition(Name)]
public sealed class PersistenceCollectionDefinition : ICollectionFixture<PersistenceDatabase>
{
    public const string Name = "Persistence";
}

/// <summary>A database with no module migrations applied, for the startup-migration tests.</summary>
public sealed class EmptyDatabase : SqlServerTestDatabase
{
    protected override bool ApplyModuleMigrations => false;
}

[CollectionDefinition(Name)]
public sealed class StartupMigrationCollectionDefinition : ICollectionFixture<EmptyDatabase>
{
    public const string Name = "StartupMigrations";
}

/// <summary>Records, when it seeds, whether the Directory migration had already been applied.</summary>
internal sealed class SchemaProbeSeeder(SeedingJournal journal, IConfiguration configuration) : IReferenceSeeder
{
    public string Name => "Test.SchemaProbe";

    public int Order => 1;

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(configuration.GetConnectionString("ServiceDesk"));
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT CASE WHEN OBJECT_ID(N'directory.TeamMemberships') IS NULL THEN 0 ELSE 1 END";
        var migrated = (int)(await command.ExecuteScalarAsync(cancellationToken))! == 1;
        journal.Events.Enqueue($"seeded:directory-migrated={migrated}");
    }
}
