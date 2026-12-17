using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ServiceDesk.Host;
using ServiceDesk.Host.Outbox;
using ServiceDesk.Host.Persistence;
using ServiceDesk.SharedKernel.Persistence;

namespace ServiceDesk.ArchitectureTests;

/// <summary>
/// B-017 AC 3: every module DbContext (registered exactly as Program registers it) has a migration for every model
/// change, and its migrations follow the conventions. Runs in the CI <c>backend</c> job; needs no database.
/// The CLI equivalent is <c>dotnet ef migrations has-pending-model-changes</c>.
/// </summary>
public sealed partial class ModulePersistenceTests
{
    private static readonly Lazy<ServiceProvider> _services = new(Build);

    public static TheoryData<string> Contexts =>
        [.. _services.Value.GetServices<ModuleDbContextRegistration>().Select(r => r.DbContextType.FullName!)];

    [Fact]
    public void At_least_one_module_DbContext_is_registered() =>
        Assert.NotEmpty(_services.Value.GetServices<ModuleDbContextRegistration>());

    [Theory]
    [MemberData(nameof(Contexts))]
    public void Module_DbContext_has_no_model_changes_without_a_migration(string context)
    {
        using var scope = _services.Value.CreateScope();
        var db = Resolve(scope, context);

        Assert.NotEmpty(db.Database.GetMigrations());
        Assert.False(
            db.Database.HasPendingModelChanges(),
            $"{context} has model changes without a migration. Add one: dotnet ef migrations add <Issue>_<Description> "
            + "--project <module project> --startup-project src/ServiceDesk.Host --context <DbContext> --output-dir Infrastructure/Migrations");
    }

    [Theory]
    [MemberData(nameof(Contexts))]
    public void Module_migrations_are_named_Issue_Description_and_live_in_Infrastructure_Migrations(string context)
    {
        using var scope = _services.Value.CreateScope();
        var db = Resolve(scope, context);
        var root = db.GetType().Namespace!; // <Module>.Infrastructure
        Assert.EndsWith(".Infrastructure", root, StringComparison.Ordinal);

        Assert.All(db.Database.GetMigrations(), id => Assert.Matches(MigrationId(), id));

        var migrationTypes = db.GetType().Assembly.GetTypes()
            .Where(t => t.GetCustomAttribute<DbContextAttribute>()?.ContextType == db.GetType())
            .ToList();
        Assert.NotEmpty(migrationTypes);
        Assert.All(migrationTypes, t => Assert.Equal($"{root}.Migrations", t.Namespace));
        Assert.All(migrationTypes, t => Assert.False(t.IsPublic, $"{t.Name} must be internal (only Contracts are public)."));
        Assert.All(migrationTypes.Where(t => t.IsSubclassOf(typeof(Migration))), t => Assert.Matches(@"^_\d+_[A-Z][A-Za-z0-9]*$", t.Name));
    }

    [Theory]
    [MemberData(nameof(Contexts))]
    public void Module_DbContext_keeps_its_tables_and_history_in_its_own_schema(string context)
    {
        using var scope = _services.Value.CreateScope();
        var db = (ModuleDbContext)Resolve(scope, context);
        var registration = _services.Value.GetServices<ModuleDbContextRegistration>().Single(r => r.DbContextType == db.GetType());

        Assert.Equal(registration.Schema, db.Schema);
        Assert.Equal(db.Schema, db.Model.GetDefaultSchema());
        Assert.All(db.Model.GetEntityTypes(), e => Assert.Equal(db.Schema, e.GetSchema()));
        var relational = db.GetService<IDbContextOptions>().Extensions.OfType<RelationalOptionsExtension>().Single();
        Assert.Equal(db.Schema, relational.MigrationsHistoryTableSchema);
    }

    private static DbContext Resolve(IServiceScope scope, string context)
    {
        var type = _services.Value.GetServices<ModuleDbContextRegistration>().Single(r => r.DbContextType.FullName == context).DbContextType;
        return (DbContext)scope.ServiceProvider.GetRequiredService(type);
    }

    /// <summary>The modules and plumbing as Program registers them; no connection string, so nothing connects.</summary>
    private static ServiceProvider Build()
    {
        var configuration = new ConfigurationBuilder().Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddOutboxDispatcher(configuration);
        services.AddServiceDeskDatabase(configuration);
        services.AddServiceDeskModules(configuration);
        return services.BuildServiceProvider();
    }

    /// <summary><c>&lt;timestamp&gt;_&lt;Issue&gt;_&lt;Description&gt;</c> (AI_WORKFLOW §5), e.g. <c>20261217151252_17_DirectorySchema</c>.</summary>
    [GeneratedRegex(@"^\d{14}_\d+_[A-Z][A-Za-z0-9]*$")]
    private static partial Regex MigrationId();
}
