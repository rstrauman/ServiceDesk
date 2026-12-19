using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Identity.Domain;
using ServiceDesk.SharedKernel.Persistence;

namespace ServiceDesk.Identity.Infrastructure;

/// <summary>
/// The Identity module's tables in schema <c>identity</c> (DATABASE §2). Migrations: <c>Infrastructure/Migrations/</c>.
/// <para>
/// It is a <see cref="ModuleDbContext"/>, not ASP.NET Core Identity's <c>IdentityDbContext&lt;...&gt;</c>, so it gets
/// the module conventions (schema, <c>datetime2(3)</c> as UTC, history table in the schema, registration and checks)
/// from the one shared base, unchanged. Identity's EF stores need only a <see cref="DbContext"/> that maps its
/// entity types; <see cref="Configurations.IdentityStoreConfiguration"/> maps them the way Identity's own context
/// does, under the DATABASE §2 table names.
/// </para>
/// <para>
/// It also holds the server-side sessions (<c>identity.Sessions</c>, D-052) and the Data Protection key ring (<c>identity.DataProtectionKeys</c>, D-050), which encrypts the
/// session cookie, so sessions survive restarts and are shared by every instance.
/// </para>
/// </summary>
internal sealed class IdentityDbContext(DbContextOptions<IdentityDbContext> options)
    : ModuleDbContext(options, SchemaName), IDataProtectionKeyContext
{
    public const string SchemaName = "identity";

    public DbSet<User> Users => Set<User>();

    public DbSet<IdentityRole<Guid>> Roles => Set<IdentityRole<Guid>>();

    public DbSet<IdentityUserRole<Guid>> UserRoles => Set<IdentityUserRole<Guid>>();

    public DbSet<Invitation> Invitations => Set<Invitation>();

    public DbSet<AuthAuditEntry> AuthAuditLog => Set<AuthAuditEntry>();

    public DbSet<UserSession> Sessions => Set<UserSession>();

    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void ConfigureModel(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(IdentityDbContext).Assembly);
}
