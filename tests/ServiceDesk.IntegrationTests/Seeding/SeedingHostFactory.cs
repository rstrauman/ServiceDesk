using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ServiceDesk.Host.Seeding;
using ServiceDesk.IntegrationTests.Http;
using ServiceDesk.SharedKernel.Seeding;

namespace ServiceDesk.IntegrationTests.Seeding;

/// <summary>
/// The real Program (Development) with test seeders added the way a module adds them, pointed at the given
/// connection string. A <see cref="StartProbe"/> is inserted as the <b>first</b> hosted service, ahead of
/// everything Program registers, to show seeding still completes before any hosted service starts.
/// The modules' own seeders are removed unless <paramref name="keepModuleSeeders"/> is set, so framework tests see
/// only their test seeders.
/// </summary>
internal sealed class SeedingHostFactory(
    string connectionString,
    Action<IServiceCollection> seeders,
    Dictionary<string, string?>? settings = null,
    bool keepModuleSeeders = false)
    : WebApplicationFactory<Program>
{
    /// <summary>A server nothing listens on: any attempt to connect fails within seconds.</summary>
    public const string UnreachableConnectionString =
        "Server=tcp:127.0.0.1,1;Database=ServiceDesk;User ID=app;Password=unused;Connect Timeout=2;Encrypt=False";

    public SeedingJournal Journal { get; } = new();

    public CapturingLoggerProvider Logs { get; } = new();

    public IReadOnlyList<LogEntry> RunnerLogs => [.. Logs.Entries.Where(e => e.Category == typeof(ReferenceSeedingRunner).FullName)];

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        var values = new Dictionary<string, string?>(settings ?? [])
        {
            ["ConnectionStrings:ServiceDesk"] = connectionString,
            ["Logging:LogLevel:ServiceDesk.Host.Seeding"] = "Debug",
        };
        values.TryAdd("Seeding:Enabled", "true"); // Overrides the test-process default (TestDefaults): this host seeds its own database.
        builder.ConfigureAppConfiguration(c => c.AddInMemoryCollection(values));
        builder.ConfigureLogging(l => l.AddProvider(Logs));
        builder.UseInMemoryDataProtectionKeys();
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton(Journal);
            services.AddScoped<ScopeProbe>();
            services.Insert(0, ServiceDescriptor.Singleton<IHostedService, StartProbe>());
            if (!keepModuleSeeders)
            {
                services.RemoveAll<ReferenceSeederRegistration>();
            }

            seeders(services);
        });
    }
}
