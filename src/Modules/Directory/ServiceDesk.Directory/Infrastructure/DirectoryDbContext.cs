using Microsoft.EntityFrameworkCore;
using ServiceDesk.Directory.Contracts;
using ServiceDesk.Directory.Domain;
using ServiceDesk.SharedKernel.Ids;
using ServiceDesk.SharedKernel.Persistence;

namespace ServiceDesk.Directory.Infrastructure;

/// <summary>The Directory module's tables in schema <c>directory</c> (DATABASE §3). Migrations: <c>Infrastructure/Migrations/</c>.</summary>
internal sealed class DirectoryDbContext(DbContextOptions<DirectoryDbContext> options) : ModuleDbContext(options, SchemaName)
{
    public const string SchemaName = "directory";

    public DbSet<Organization> Organizations => Set<Organization>();

    public DbSet<Team> Teams => Set<Team>();

    public DbSet<TeamMembership> TeamMemberships => Set<TeamMembership>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);
        configurationBuilder
            .AddStronglyTypedId<TeamId, int>()
            .AddStronglyTypedId<OrganizationId, int>()
            .AddStronglyTypedId<UserId, Guid>();
    }

    protected override void ConfigureModel(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(DirectoryDbContext).Assembly);
}
