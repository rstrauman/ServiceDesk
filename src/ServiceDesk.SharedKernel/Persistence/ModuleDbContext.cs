using Microsoft.EntityFrameworkCore;

namespace ServiceDesk.SharedKernel.Persistence;

/// <summary>
/// Base class for a module's DbContext (DATABASE §1, ARCHITECTURE §2.3). It puts every table in the module's
/// schema and applies the shared column conventions (<see cref="ModelConventions.ApplyModuleConventions"/>:
/// <c>datetime2(3)</c>, read back as UTC). Register it with
/// <see cref="ModuleDbContextServiceCollectionExtensions.AddModuleDbContext{TContext}"/>, which adds the SQL Server
/// settings (compatibility level 170, <c>__EFMigrationsHistory</c> in the same schema).
/// <para>
/// A module context lives in <c>Infrastructure/</c> and stays <c>internal</c>; other modules read through the
/// module's <c>Contracts</c>. Its migrations live in <c>Infrastructure/Migrations/</c> (see
/// <see cref="ModuleDbContextServiceCollectionExtensions.AddModuleDbContext{TContext}"/> for the commands).
/// </para>
/// </summary>
/// <example>
/// <code>
/// internal sealed class DirectoryDbContext(DbContextOptions&lt;DirectoryDbContext&gt; options)
///     : ModuleDbContext(options, SchemaName)
/// {
///     public const string SchemaName = "directory";
///
///     protected override void ConfigureModel(ModelBuilder modelBuilder) =&gt;
///         modelBuilder.ApplyConfigurationsFromAssembly(typeof(DirectoryDbContext).Assembly);
/// }
/// </code>
/// </example>
public abstract class ModuleDbContext : DbContext
{
    protected ModuleDbContext(DbContextOptions options, string schema)
        : base(options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(schema);
        Schema = schema;
    }

    /// <summary>The module's SQL schema, e.g. <c>directory</c>.</summary>
    public string Schema { get; }

    /// <summary>Maps the module's entities. The default schema is already set; for the outbox call <c>modelBuilder.AddOutbox(Schema)</c>.</summary>
    protected abstract void ConfigureModel(ModelBuilder modelBuilder);

    /// <summary>Adds module-specific conventions, such as strongly-typed ID converters. Call the base implementation first.</summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);
        configurationBuilder.ApplyModuleConventions();
    }

    protected sealed override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        ConfigureModel(modelBuilder);
    }
}
