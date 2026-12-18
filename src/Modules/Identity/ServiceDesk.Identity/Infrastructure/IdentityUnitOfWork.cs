using ServiceDesk.Identity.Application;
using ServiceDesk.Identity.Domain;

namespace ServiceDesk.Identity.Infrastructure;

internal sealed class IdentityUnitOfWork(IdentityDbContext db) : IIdentityUnitOfWork
{
    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    public Task ReloadAsync(User user, CancellationToken cancellationToken) => db.Entry(user).ReloadAsync(cancellationToken);
}
