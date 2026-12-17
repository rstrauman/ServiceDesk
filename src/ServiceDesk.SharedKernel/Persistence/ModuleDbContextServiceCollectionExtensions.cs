using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ServiceDesk.SharedKernel.Outbox;

namespace ServiceDesk.SharedKernel.Persistence;

/// <summary>A module DbContext registered with <c>AddModuleDbContext</c>. The Host migrates each one (B-017).</summary>
public sealed record ModuleDbContextRegistration(Type DbContextType, string Schema);

/// <summary>
/// Configures a module DbContext's database provider. Implemented by the Host, which owns the connection string
/// and the provider package: SQL Server, compatibility level 170, <c>__EFMigrationsHistory</c> in
/// <paramref name="schema"/>, migrations from the context's own assembly (DATABASE §1).
/// </summary>
/// <remarks>
/// It is an abstraction because SharedKernel may reference EF Core Relational but not the SQL Server provider
/// (ARCHITECTURE §2.5, D-044), and modules never reference the Host.
/// </remarks>
public interface IModuleDatabaseProvider
{
    void Configure(DbContextOptionsBuilder options, string schema);
}

public static class ModuleDbContextServiceCollectionExtensions
{
    /// <summary>
    /// Registers a module's DbContext the DATABASE §1 way. Call once from <c>Add&lt;Name&gt;Module</c>:
    /// <code>services.AddModuleDbContext&lt;DirectoryDbContext&gt;(DirectoryDbContext.SchemaName);</code>
    /// <list type="bullet">
    /// <item>The context is scoped, configured by the Host's <see cref="IModuleDatabaseProvider"/>.</item>
    /// <item>In Development (<c>Database:MigrateAtStartup</c>) the Host applies its migrations at startup, before
    /// reference seeding. Integration-test databases apply them once per collection.</item>
    /// <item><paramref name="useOutbox"/> adds the commit signal (<c>UseOutbox</c>) and registers the context with the
    /// outbox dispatcher (<c>AddOutbox</c>); the model must then call <c>modelBuilder.AddOutbox(Schema)</c>.</item>
    /// </list>
    /// Migrations go in the module's <c>Infrastructure/Migrations/</c>, named <c>&lt;Issue&gt;_&lt;Description&gt;</c>
    /// (AI_WORKFLOW §5). From the repository root:
    /// <code>
    /// dotnet tool restore
    /// dotnet ef migrations add 17_DirectorySchema --project src/Modules/Directory/ServiceDesk.Directory --startup-project src/ServiceDesk.Host --context DirectoryDbContext --output-dir Infrastructure/Migrations
    /// </code>
    /// The tool generates the migration class as <c>public</c>; change it to <c>internal</c> (only Contracts are
    /// public, which the architecture tests enforce). A test fails the build if a model change has no migration.
    /// </summary>
    /// <param name="schema">The module's schema; must equal the <see cref="ModuleDbContext.Schema"/> the context passes to its base.</param>
    public static IServiceCollection AddModuleDbContext<TContext>(this IServiceCollection services, string schema, bool useOutbox = false)
        where TContext : ModuleDbContext
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(schema);

        if (services.Any(d => d.ImplementationInstance is ModuleDbContextRegistration r && r.DbContextType == typeof(TContext)))
        {
            throw new InvalidOperationException($"{typeof(TContext).Name} is already registered.");
        }

        services.AddDbContext<TContext>((sp, options) =>
        {
            sp.GetRequiredService<IModuleDatabaseProvider>().Configure(options, schema);
            if (useOutbox)
            {
                options.UseOutbox(sp);
            }
        });

        if (useOutbox)
        {
            services.AddOutbox<TContext>();
        }

        return services.AddSingleton(new ModuleDbContextRegistration(typeof(TContext), schema));
    }
}
