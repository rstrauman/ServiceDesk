using System.Reflection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using ServiceDesk.Host.Seeding;
using ServiceDesk.SharedKernel.Persistence;

namespace ServiceDesk.Host.Persistence;

public static class ServiceDeskDatabaseExtensions
{
    /// <summary>
    /// Registers the module persistence plumbing (B-017): the SQL Server settings for every module DbContext
    /// (<see cref="IModuleDatabaseProvider"/>), startup migrations (<c>Database:MigrateAtStartup</c>) and the
    /// reference-seeding runner (B-010), sequenced by <see cref="DatabaseStartupRunner"/>.
    /// </summary>
    public static IServiceCollection AddServiceDeskDatabase(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IModuleDatabaseProvider, SqlServerModuleDatabaseProvider>();
        services.AddOptions<DatabaseOptions>()
            .Bind(configuration.GetSection(DatabaseOptions.SectionName))
            .PostConfigure<IHostEnvironment>((o, environment) => o.MigrateAtStartup ??= environment.IsDevelopment());
        services.TryAddSingleton<ModuleMigrator>();
        services.AddReferenceSeedingRunner(configuration);
        services.AddHostedService<DatabaseStartupRunner>();
        return services;
    }

    /// <summary>
    /// Checks the database settings right after <c>Build()</c>, before the host runs (the
    /// <c>ValidateLocalFileStorage</c> pattern): <c>Database</c> and <c>Seeding</c> bind and validate, and every
    /// module DbContext is registered once, with its own schema matching the one its context declares.
    /// </summary>
    public static WebApplication ValidateServiceDeskDatabase(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        if (ReferenceSeedingRunner.IsDocumentGenerator(Assembly.GetEntryAssembly()?.GetName().Name))
        {
            return app;
        }

        _ = app.Services.GetRequiredService<IOptions<DatabaseOptions>>().Value;
        _ = app.Services.GetRequiredService<IOptions<ReferenceSeedingOptions>>().Value;

        var registrations = app.Services.GetServices<ModuleDbContextRegistration>().ToList();
        if (registrations.GroupBy(r => r.Schema, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } shared)
        {
            throw new InvalidOperationException(
                $"Module DbContexts {string.Join(", ", shared.Select(r => r.DbContextType.Name))} share schema '{shared.Key}'; each module has its own.");
        }

        using var scope = app.Services.CreateScope();
        foreach (var registration in registrations)
        {
            var db = (ModuleDbContext)scope.ServiceProvider.GetRequiredService(registration.DbContextType);
            if (!string.Equals(db.Schema, registration.Schema, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"{registration.DbContextType.Name} is registered with schema '{registration.Schema}' but declares '{db.Schema}'.");
            }
        }

        return app;
    }
}
