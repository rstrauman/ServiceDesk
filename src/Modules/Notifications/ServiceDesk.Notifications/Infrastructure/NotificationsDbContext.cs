using Microsoft.EntityFrameworkCore;
using ServiceDesk.Notifications.Domain;
using ServiceDesk.SharedKernel.Persistence;

namespace ServiceDesk.Notifications.Infrastructure;

/// <summary>
/// The Notifications module's tables in schema <c>notifications</c> (DATABASE §6). Notifications only consumes
/// integration events, so it has no outbox. Migrations: <c>Infrastructure/Migrations/</c>.
/// </summary>
internal sealed class NotificationsDbContext(DbContextOptions<NotificationsDbContext> options) : ModuleDbContext(options, SchemaName)
{
    public const string SchemaName = "notifications";

    public DbSet<EmailMessage> EmailMessages => Set<EmailMessage>();

    protected override void ConfigureModel(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(NotificationsDbContext).Assembly);
}
