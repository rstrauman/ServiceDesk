using System.Runtime.CompilerServices;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using ServiceDesk.Host;
using ServiceDesk.Host.Outbox;
using ServiceDesk.Host.Persistence;

namespace ServiceDesk.IntegrationTests.Sql;

/// <summary>The modules and persistence plumbing exactly as Program registers them, without starting a host.</summary>
internal static class ModuleServices
{
    /// <summary>A provider with every module (scoped DbContexts, contracts) on <paramref name="connectionString"/>.</summary>
    public static ServiceProvider Build(string connectionString)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:ServiceDesk"] = connectionString })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton<IHostEnvironment>(new HostingEnvironment { EnvironmentName = Environments.Development });
        services.AddOutboxDispatcher(configuration); // The outbox signal, for modules registered with useOutbox.
        services.AddServiceDeskDatabase(configuration);
        services.AddServiceDeskModules(configuration);
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }
}

/// <summary>Process-wide test defaults, set before any test host is built.</summary>
internal static class TestDefaults
{
    /// <summary>
    /// Test hosts run Program in Development, where startup migrations default to on. They would migrate the
    /// developer's database from appsettings.Development.json (TESTING §3: tests never touch it), so they are off
    /// for every host in this process. A test of the real default overrides it with
    /// <c>["Database:MigrateAtStartup"] = null</c>; one that wants migrations sets <c>"true"</c>.
    /// </summary>
    [ModuleInitializer]
#pragma warning disable CA2255 // A test assembly, not a library: this must run before any test host reads its configuration.
    internal static void DisableStartupMigrations() =>
#pragma warning restore CA2255
        Environment.SetEnvironmentVariable("Database__MigrateAtStartup", "false");

    /// <summary>
    /// Reference seeding is off for every test host too, for the same reason: modules register real seeders (B-011),
    /// which would write to the developer's database. <c>SeedingHostFactory</c> turns it back on for its test database.
    /// </summary>
    [ModuleInitializer]
#pragma warning disable CA2255 // See above.
    internal static void DisableReferenceSeeding() =>
#pragma warning restore CA2255
        Environment.SetEnvironmentVariable("Seeding__Enabled", "false");

    /// <summary>
    /// The email sender and retention jobs (B-013) would query the database of whatever host starts them, the
    /// developer's included, so they are off for every host in this process. Email tests turn them on with
    /// <c>["Email:JobsEnabled"] = "true"</c>.
    /// </summary>
    [ModuleInitializer]
#pragma warning disable CA2255 // As above.
    internal static void DisableEmailJobs() =>
#pragma warning restore CA2255
        Environment.SetEnvironmentVariable("Email__JobsEnabled", "false");

    /// <summary>
    /// The daily session cleanup (D-052) would delete rows in whatever database a host points at, the developer's
    /// included, so it is off for every host in this process. A test turns it on with
    /// <c>["Identity:SessionCleanupEnabled"] = "true"</c>.
    /// </summary>
    [ModuleInitializer]
#pragma warning disable CA2255 // As above.
    internal static void DisableSessionCleanup() =>
#pragma warning restore CA2255
        Environment.SetEnvironmentVariable("Identity__SessionCleanupEnabled", "false");
}
