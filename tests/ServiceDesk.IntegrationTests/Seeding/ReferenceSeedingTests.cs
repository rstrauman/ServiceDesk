using System.Net;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ServiceDesk.Host.Persistence;
using ServiceDesk.Host.Seeding;
using ServiceDesk.IntegrationTests.Http;
using ServiceDesk.SharedKernel.Seeding;

namespace ServiceDesk.IntegrationTests.Seeding;

/// <summary>B-010 reference-seeding framework against real SQL Server (DATABASE §10, ARCHITECTURE §3.2).</summary>
[Collection(SeedingCollectionDefinition.Name)]
public sealed class ReferenceSeedingTests(SeedingDatabase database) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await database.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    // AC 1, AC 5: a seeder run twice produces exactly one row.
    [Fact]
    public async Task B010_seeder_run_on_two_startups_writes_exactly_one_row()
    {
        for (var run = 1; run <= 2; run++)
        {
            await using var factory = new SeedingHostFactory(database.ConnectionString, s => s.AddReferenceSeeder<ItemSeeder>());
            using var client = factory.CreateClient();

            Assert.Equal(["Test.Items"], factory.Journal.Seeders);
            Assert.Equal(1, await database.CountItemsAsync(ItemSeeder.Code));
        }
    }

    // AC 2, AC 5: order, own scope, logging, and everything finishes before any hosted service (the web server included) starts.
    [Fact]
    public async Task B010_seeders_run_in_order_each_in_its_own_scope_before_the_host_starts()
    {
        await using var factory = new SeedingHostFactory(database.ConnectionString, s => s
            .AddReferenceSeeder<LastSeeder>()
            .AddReferenceSeeder<TiedSeeder>()
            .AddReferenceSeeder<ItemSeeder>()
            .AddReferenceSeeder<FirstSeeder>());
        using var client = factory.CreateClient();

        Assert.Equal(["Test.First", "Test.Items", "Test.Items.Tied", "Test.Last"], factory.Journal.Seeders);
        Assert.All(factory.Journal.Runs, r => Assert.True(r.GotOwnScope, $"{r.Seeder} was not given its own scope's provider"));
        Assert.Equal(4, factory.Journal.Runs.Select(r => r.ScopeId).Distinct().Count());
        Assert.Equal(
            ["seeded:Test.First", "seeded:Test.Items", "seeded:Test.Items.Tied", "seeded:Test.Last", StartProbe.Started],
            factory.Journal.Events);

        var completed = factory.RunnerLogs.Where(e => e.Level == LogLevel.Information).Select(e => e.Message).ToList();
        Assert.Equal(4, completed.Count);
        Assert.All(
            factory.Journal.Seeders.Zip(completed),
            pair => Assert.Matches($"^Reference seeder {pair.First} completed in \\d+ ms\\.$", pair.Second));

        using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative), Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // AC 2, AC 5: a failing seeder stops startup, with a clear log entry and no secret anywhere.
    [Fact]
    public async Task B010_failing_seeder_stops_startup_and_logs_no_secret()
    {
        await using var factory = new SeedingHostFactory(database.ConnectionString, s => s
            .AddReferenceSeeder<FirstSeeder>()
            .AddReferenceSeeder<FailingSeeder>()
            .AddReferenceSeeder<LastSeeder>());

        var error = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Equal(["Test.First", "Test.Failing"], factory.Journal.Seeders);
        Assert.DoesNotContain(StartProbe.Started, factory.Journal.Events);

        var failure = Assert.Single(factory.RunnerLogs, e => e.Level == LogLevel.Critical);
        Assert.Contains("Reference seeder Test.Failing failed", failure.Message, StringComparison.Ordinal);
        Assert.Contains("System.InvalidOperationException <- System.FormatException", failure.Message, StringComparison.Ordinal);
        Assert.Contains(nameof(FailingSeeder), failure.Message, StringComparison.Ordinal); // The stack trace, for diagnosis.
        Assert.Contains(Flatten(error), e => e.Message.Contains("Reference seeder 'Test.Failing' failed", StringComparison.Ordinal));

        Assert.All(factory.Logs.Entries, e =>
        {
            Assert.DoesNotContain(FailingSeeder.Secret, e.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(FailingSeeder.Secret, e.Exception?.ToString() ?? string.Empty, StringComparison.Ordinal);
        });
        Assert.All(Flatten(error), e => Assert.DoesNotContain(FailingSeeder.Secret, e.ToString(), StringComparison.Ordinal));

        // The lock went with the failed instance: the next one gets it at once.
        await using var next = new SeedingHostFactory(
            database.ConnectionString, s => s.AddReferenceSeeder<ItemSeeder>(), new() { ["Seeding:LockTimeout"] = "00:00:02" });
        using var client = next.CreateClient();
        Assert.Equal(1, await database.CountItemsAsync(ItemSeeder.Code));
    }

    // AC 4, AC 5: Seeding:Enabled=false skips seeding without touching the database.
    [Fact]
    public async Task B010_disabled_seeding_skips_every_seeder_and_never_connects()
    {
        await using var factory = new SeedingHostFactory(
            SeedingHostFactory.UnreachableConnectionString,
            s => s.AddReferenceSeeder<ItemSeeder>().AddReferenceSeeder<FirstSeeder>(),
            new() { ["Seeding:Enabled"] = "false" });
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(factory.Journal.Runs);
        Assert.Contains(factory.RunnerLogs, e => e.Level == LogLevel.Information && e.Message.Contains("Seeding:Enabled=false", StringComparison.Ordinal));
    }

    // Brief: with no seeders the runner logs once at Debug and never opens a connection.
    [Fact]
    public async Task B010_no_seeders_logs_once_at_debug_and_never_connects()
    {
        await using var factory = new SeedingHostFactory(SeedingHostFactory.UnreachableConnectionString, _ => { });
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var entry = Assert.Single(factory.RunnerLogs);
        Assert.Equal(LogLevel.Debug, entry.Level);
    }

    [Fact]
    public async Task B010_two_seeders_with_the_same_name_stop_startup()
    {
        await using var factory = new SeedingHostFactory(database.ConnectionString, s => s
            .AddReferenceSeeder<FirstSeeder>()
            .AddReferenceSeeder<DuplicateNameSeeder>());

        var error = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains(Flatten(error), e => e.Message.Contains("More than one reference seeder is named 'Test.First'", StringComparison.Ordinal));
        Assert.Empty(factory.Journal.Runs);
    }

    // AC 3, AC 5: two instances starting at once seed once.
    [Fact]
    public async Task B010_two_instances_starting_concurrently_seed_once()
    {
        var rendezvous = new Rendezvous();
        using var first = BuildHost(database.ConnectionString, rendezvous);
        using var second = BuildHost(database.ConnectionString, rendezvous);

        await Task.WhenAll(Task.Run(() => first.StartAsync(Ct), Ct), Task.Run(() => second.StartAsync(Ct), Ct));

        Assert.Equal(1, await database.CountItemsAsync(RendezvousItemSeeder.Code));
        Assert.Equal(1, rendezvous.MaxActive);
        await Task.WhenAll(first.StopAsync(Ct), second.StopAsync(Ct));
    }

    // AC 3: an instance that can't get the lock in time doesn't start.
    [Fact]
    public async Task B010_lock_held_elsewhere_past_the_timeout_stops_startup()
    {
        await using var holder = new SqlConnection(database.ConnectionString);
        await holder.OpenAsync(Ct);
        await using (var take = holder.CreateCommand())
        {
            take.CommandText = "EXEC sp_getapplock @Resource = @r, @LockMode = 'Exclusive', @LockOwner = 'Session'";
            take.Parameters.AddWithValue("@r", ReferenceSeedingRunner.LockResource);
            await take.ExecuteNonQueryAsync(Ct);
        }

        try
        {
            await using var factory = new SeedingHostFactory(
                database.ConnectionString, s => s.AddReferenceSeeder<ItemSeeder>(), new() { ["Seeding:LockTimeout"] = "00:00:01" });

            var error = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

            Assert.Contains(Flatten(error), e => e.Message.Contains($"could not take the application lock '{ReferenceSeedingRunner.LockResource}'", StringComparison.Ordinal));
            Assert.Contains(factory.RunnerLogs, e => e.Level == LogLevel.Critical && e.Message.Contains("System.TimeoutException", StringComparison.Ordinal));
            Assert.Empty(factory.Journal.Runs);
            Assert.Equal(0, await database.CountItemsAsync(ItemSeeder.Code));
        }
        finally
        {
            await using var release = holder.CreateCommand();
            release.CommandText = "EXEC sp_releaseapplock @Resource = @r, @LockOwner = 'Session'";
            release.Parameters.AddWithValue("@r", ReferenceSeedingRunner.LockResource);
            await release.ExecuteNonQueryAsync(Ct);
        }
    }

    // AC 4: reference seeding is not demo data; the runner seeds in Production too.
    // (Program itself refuses this test server's TrustServerCertificate=True outside Development, so a plain host is used.)
    [Fact]
    public async Task B010_seeding_runs_in_production()
    {
        var journal = new SeedingJournal();
        using var host = BuildHost(database.ConnectionString, rendezvous: null, Environments.Production, journal);

        await host.StartAsync(Ct);

        Assert.Equal(["Test.Items"], journal.Seeders);
        Assert.Equal(1, await database.CountItemsAsync(ItemSeeder.Code));
        await host.StopAsync(Ct);
    }

    [Fact]
    public void AddReferenceSeeder_same_type_twice_registers_it_once()
    {
        var services = new ServiceCollection().AddReferenceSeeder<FirstSeeder>().AddReferenceSeeder<FirstSeeder>();

        Assert.Single(services, d => d.ServiceType == typeof(ReferenceSeederRegistration));
        Assert.Single(services, d => d.ServiceType == typeof(FirstSeeder));
    }

    [Theory]
    [InlineData("GetDocument.Insider", true)]
    [InlineData("ServiceDesk.Host", false)]
    [InlineData(null, false)]
    public void IsDocumentGenerator_detects_the_build_time_OpenAPI_export(string? entryAssembly, bool expected) =>
        Assert.Equal(expected, ReferenceSeedingRunner.IsDocumentGenerator(entryAssembly));

    private static IHost BuildHost(string connectionString, Rendezvous? rendezvous, string environment = "Development", SeedingJournal? journal = null)
    {
        var builder = Microsoft.Extensions.Hosting.Host.CreateApplicationBuilder(
            new HostApplicationBuilderSettings { DisableDefaults = true, EnvironmentName = environment });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:ServiceDesk"] = connectionString });
        builder.Services.AddServiceDeskDatabase(builder.Configuration);
        builder.Services.AddSingleton(journal ?? new SeedingJournal());
        builder.Services.AddScoped<ScopeProbe>();
        if (rendezvous is null)
        {
            builder.Services.AddReferenceSeeder<ItemSeeder>();
        }
        else
        {
            builder.Services.AddSingleton(rendezvous);
            builder.Services.AddReferenceSeeder<RendezvousItemSeeder>();
        }

        return builder.Build();
    }

    private static IEnumerable<Exception> Flatten(Exception error)
    {
        for (Exception? e = error; e is not null; e = e.InnerException)
        {
            yield return e;
            if (e is AggregateException aggregate)
            {
                foreach (var inner in aggregate.InnerExceptions.SelectMany(Flatten))
                {
                    yield return inner;
                }
            }
        }
    }
}
