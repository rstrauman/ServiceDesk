using System.Collections.Concurrent;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ServiceDesk.IntegrationTests.Sql;
using ServiceDesk.SharedKernel.Seeding;

namespace ServiceDesk.IntegrationTests.Seeding;

/// <summary>
/// One database for the seeding collection, with a test-only reference table. It deliberately has no unique
/// constraint, so a double seed shows up as two rows instead of an error.
/// </summary>
public sealed class SeedingDatabase : SqlServerTestDatabase
{
    public const string Schema = "seeding_test";

    protected override string[] Schemas => [Schema];

    public async Task<int> CountItemsAsync(string code)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) FROM {Schema}.Items WHERE Code = @code";
        command.Parameters.AddWithValue("@code", code);
        return (int)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    protected override async Task CreateSchemaAsync(CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            EXEC('CREATE SCHEMA {Schema}');
            CREATE TABLE {Schema}.Items (Id int IDENTITY PRIMARY KEY, Code nvarchar(50) NOT NULL);
            """;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}

[CollectionDefinition(Name)]
public sealed class SeedingCollectionDefinition : ICollectionFixture<SeedingDatabase>
{
    public const string Name = "Seeding";
}

internal sealed record SeedRun(string Seeder, Guid ScopeId, bool GotOwnScope);

/// <summary>Everything the test seeders and the start probe did, in order. One per host (or shared on purpose).</summary>
internal sealed class SeedingJournal
{
    public ConcurrentQueue<SeedRun> Runs { get; } = new();

    public ConcurrentQueue<string> Events { get; } = new();

    public string[] Seeders => [.. Runs.Select(r => r.Seeder)];
}

/// <summary>A scoped service, to show which DI scope a seeder ran in.</summary>
internal sealed class ScopeProbe
{
    public Guid Id { get; } = Guid.NewGuid();
}

/// <summary>Records each run; checks that the provider it is given is the scope it was resolved from.</summary>
internal abstract class RecordingSeeder(SeedingJournal journal, ScopeProbe scope) : IReferenceSeeder
{
    public abstract string Name { get; }

    public abstract int Order { get; }

    public virtual Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        journal.Runs.Enqueue(new SeedRun(Name, scope.Id, ReferenceEquals(services.GetRequiredService<ScopeProbe>(), scope)));
        journal.Events.Enqueue($"seeded:{Name}");
        return Task.CompletedTask;
    }
}

internal sealed class FirstSeeder(SeedingJournal journal, ScopeProbe scope) : RecordingSeeder(journal, scope)
{
    public override string Name => "Test.First";

    public override int Order => 1;
}

internal sealed class LastSeeder(SeedingJournal journal, ScopeProbe scope) : RecordingSeeder(journal, scope)
{
    public override string Name => "Test.Last";

    public override int Order => 100;
}

/// <summary>Same order as <see cref="ItemSeeder"/>: ties are broken by name.</summary>
internal sealed class TiedSeeder(SeedingJournal journal, ScopeProbe scope) : RecordingSeeder(journal, scope)
{
    public override string Name => "Test.Items.Tied";

    public override int Order => 10;
}

/// <summary>Idempotent the way real seeders must be: check, then insert only what is missing.</summary>
internal sealed class ItemSeeder(SeedingJournal journal, ScopeProbe scope, IConfiguration configuration) : RecordingSeeder(journal, scope)
{
    public const string Code = "alpha";

    public override string Name => "Test.Items";

    public override int Order => 10;

    public override async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        await base.SeedAsync(services, cancellationToken);
        await SeedItemAsync(configuration, Code, beforeInsert: null, cancellationToken);
    }

    internal static async Task SeedItemAsync(IConfiguration configuration, string code, Func<Task>? beforeInsert, CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(configuration.GetConnectionString("ServiceDesk"));
        await connection.OpenAsync(cancellationToken);
        await using var check = connection.CreateCommand();
        check.CommandText = $"SELECT COUNT(*) FROM {SeedingDatabase.Schema}.Items WHERE Code = @code";
        check.Parameters.AddWithValue("@code", code);
        if ((int)(await check.ExecuteScalarAsync(cancellationToken))! > 0)
        {
            return;
        }

        if (beforeInsert is not null)
        {
            await beforeInsert();
        }

        await using var insert = connection.CreateCommand();
        insert.CommandText = $"INSERT INTO {SeedingDatabase.Schema}.Items (Code) VALUES (@code)";
        insert.Parameters.AddWithValue("@code", code);
        await insert.ExecuteNonQueryAsync(cancellationToken);
    }
}

internal sealed class FailingSeeder(SeedingJournal journal, ScopeProbe scope) : RecordingSeeder(journal, scope)
{
    public const string Secret = "Adm1n-Pa55-SEED-9d2c";

    public override string Name => "Test.Failing";

    public override int Order => 50;

    public override async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        await base.SeedAsync(services, cancellationToken);
        throw new InvalidOperationException($"Could not create the first admin with password {Secret}",
            new FormatException($"inner detail {Secret}"));
    }
}

internal sealed class DuplicateNameSeeder(SeedingJournal journal, ScopeProbe scope) : RecordingSeeder(journal, scope)
{
    public override string Name => "Test.First";

    public override int Order => 2;
}

/// <summary>
/// Shared by two hosts. Each seeder run checks for the row, then waits here until the other host's seeder
/// has also checked (or <see cref="Timeout"/> passes), then inserts. Without the application lock both
/// runs see no row and both insert; with it, the second run only starts after the first committed.
/// </summary>
internal sealed class Rendezvous
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);

    private readonly TaskCompletionSource _bothArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _arrived;
    private int _active;
    private int _maxActive;

    /// <summary>The most seeder runs that were ever inside the seeder at the same time.</summary>
    public int MaxActive => Volatile.Read(ref _maxActive);

    public void Enter()
    {
        var active = Interlocked.Increment(ref _active);
        int max;
        while (active > (max = Volatile.Read(ref _maxActive)) && Interlocked.CompareExchange(ref _maxActive, active, max) != max)
        {
        }
    }

    public void Leave() => Interlocked.Decrement(ref _active);

    public async Task MeetAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.Increment(ref _arrived) >= 2)
        {
            _bothArrived.TrySetResult();
        }

        await Task.WhenAny(_bothArrived.Task, Task.Delay(Timeout, cancellationToken));
    }
}

internal sealed class RendezvousItemSeeder(Rendezvous rendezvous, IConfiguration configuration) : IReferenceSeeder
{
    public const string Code = "concurrent";

    public string Name => "Test.Rendezvous";

    public int Order => 10;

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        rendezvous.Enter();
        try
        {
            await ItemSeeder.SeedItemAsync(configuration, Code, () => rendezvous.MeetAsync(cancellationToken), cancellationToken);
        }
        finally
        {
            rendezvous.Leave();
        }
    }
}

/// <summary>A hosted service that records when the host starts it (after seeding, or never if seeding fails).</summary>
internal sealed class StartProbe(SeedingJournal journal) : IHostedService
{
    public const string Started = "hosted-service-started";

    public Task StartAsync(CancellationToken cancellationToken)
    {
        journal.Events.Enqueue(Started);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
