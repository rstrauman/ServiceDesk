using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ServiceDesk.Host.Persistence;
using ServiceDesk.IntegrationTests.Http;
using ServiceDesk.IntegrationTests.Seeding;
using ServiceDesk.SharedKernel.Persistence;
using ServiceDesk.SharedKernel.Seeding;

namespace ServiceDesk.IntegrationTests.Persistence;

/// <summary>B-017 AC 2 and AC 7: startup migrations through the real Program.</summary>
[Collection(StartupMigrationCollectionDefinition.Name)]
public sealed class StartupMigrationTests(EmptyDatabase database, ProductionHostFactory production) : IClassFixture<ProductionHostFactory>
{
    /// <summary>Encrypted, so Program accepts it in Production (D-045), and nothing listens: any connection attempt fails.</summary>
    private const string _unreachableEncrypted =
        "Server=tcp:127.0.0.1,1;Database=ServiceDesk;User ID=app;Password=unused-9f2e;Connect Timeout=2;Encrypt=True";

    /// <summary>Removes the test-process default (<c>TestDefaults</c>), so the environment's own default applies.</summary>
    private static readonly Dictionary<string, string?> _environmentDefault = new() { ["Database:MigrateAtStartup"] = null };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task B017_development_migrates_every_module_then_seeds_before_serving()
    {
        for (var run = 1; run <= 2; run++)
        {
            await using var factory = new SeedingHostFactory(database.ConnectionString, s => s.AddReferenceSeeder<SchemaProbeSeeder>(), _environmentDefault);
            using var client = factory.CreateClient();

            // The seeder saw the migrated schema, and the host started only after both.
            Assert.Equal(["seeded:directory-migrated=True", StartProbe.Started], factory.Journal.Events);

            // One entry per module context, each in registration order; Directory is among them.
            var migrated = MigratorLogs(factory.Logs).Where(e => e.Level == LogLevel.Information).Select(e => e.Message).ToList();
            var registrations = factory.Services.GetServices<ModuleDbContextRegistration>().ToList();
            var contexts = registrations.Select(r => r.DbContextType.Name).ToList();
            Assert.Equal(contexts.Count, migrated.Count);
            Assert.Contains("DirectoryDbContext", contexts);

            // The first startup applies every migration of each context; the second finds nothing pending.
            using var scope = factory.Services.CreateScope();
            var applied = registrations.Select(r => run == 1 ? ((DbContext)scope.ServiceProvider.GetRequiredService(r.DbContextType)).Database.GetMigrations().Count() : 0);
            Assert.All(contexts.Zip(applied, migrated), item =>
                Assert.Matches($"^Migrated {item.First}: applied {item.Second} migration\\(s\\) in \\d+ ms\\.$", item.Third));

            using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative), Ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        await using var connection = new SqlConnection(database.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM directory.__EFMigrationsHistory WHERE MigrationId LIKE '%[_]17[_]DirectorySchema'";
        Assert.Equal(1, (int)(await command.ExecuteScalarAsync(Ct))!);
    }

    [Fact]
    public async Task B017_development_with_MigrateAtStartup_false_never_connects()
    {
        await using var factory = new SeedingHostFactory(
            SeedingHostFactory.UnreachableConnectionString, _ => { }, new() { ["Database:MigrateAtStartup"] = "false" });
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(MigratorLogs(factory.Logs), e => e.Level == LogLevel.Information && e.Message.Contains("Database:MigrateAtStartup=false", StringComparison.Ordinal));
    }

    [Fact]
    public async Task B017_production_does_not_migrate_by_default_and_never_connects()
    {
        var logs = new CapturingLoggerProvider();
        using var factory = Configure(logs, _environmentDefault);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(MigratorLogs(logs), e => e.Level == LogLevel.Information && e.Message.Contains("Database:MigrateAtStartup=false", StringComparison.Ordinal));
    }

    [Fact]
    public void B017_production_with_MigrateAtStartup_true_migrates_and_a_failure_stops_startup()
    {
        var logs = new CapturingLoggerProvider();
        using var factory = Configure(logs, new() { ["Database:MigrateAtStartup"] = "true" });

        var error = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        // The first registered module context is the first to fail.
        Assert.Contains(Flatten(error), e => Regex.IsMatch(e.Message, @"^Migrating \w+DbContext failed \(Microsoft\.Data\.SqlClient\.SqlException"));
        Assert.Contains(MigratorLogs(logs), e => e.Level == LogLevel.Critical);
        Assert.All(Flatten(error), e => Assert.DoesNotContain("unused-9f2e", e.Message, StringComparison.Ordinal));
    }

    // The #83 pattern: settings are checked right after Build(), so the reason surfaces from Program itself.
    [Fact]
    public void B017_an_invalid_MigrateAtStartup_value_stops_startup_right_after_Build()
    {
        using var development = new ServiceDeskFactory();
        using var factory = development.WithWebHostBuilder(b => b.ConfigureAppConfiguration(c =>
            c.AddInMemoryCollection(new Dictionary<string, string?> { ["Database:MigrateAtStartup"] = "maybe" })));

        var error = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains(Flatten(error), e => e is InvalidOperationException && e.Message.Contains("Database:MigrateAtStartup", StringComparison.Ordinal));
    }

    [Fact]
    public void B017_a_module_context_registered_with_another_schema_stops_startup()
    {
        using var development = new ServiceDeskFactory();
        using var factory = development.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
            s.AddModuleDbContext<PlumbingDbContext>("directory_typo")));

        var error = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains(Flatten(error), e => e.Message.Contains("PlumbingDbContext is registered with schema 'directory_typo' but declares 'plumbing_test'", StringComparison.Ordinal));
    }

    [Fact]
    public void B017_two_module_contexts_sharing_a_schema_stop_startup()
    {
        using var development = new ServiceDeskFactory();
        using var factory = development.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
            s.AddModuleDbContext<PlumbingDbContext>("directory")));

        var error = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains(Flatten(error), e => e.Message.Contains("share schema 'directory'", StringComparison.Ordinal));
    }

    private WebApplicationFactory<Program> Configure(CapturingLoggerProvider logs, Dictionary<string, string?> settings) =>
        production.WithConnectionString(_unreachableEncrypted).WithWebHostBuilder(b => b
            .ConfigureAppConfiguration(c => c.AddInMemoryCollection(settings))
            .ConfigureLogging(l => l.AddProvider(logs)));

    private static IEnumerable<LogEntry> MigratorLogs(CapturingLoggerProvider logs) =>
        logs.Entries.Where(e => e.Category == typeof(ModuleMigrator).FullName);

    private static IEnumerable<Exception> Flatten(Exception error)
    {
        for (var e = error; e is not null; e = e.InnerException)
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
