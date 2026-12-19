using Microsoft.EntityFrameworkCore;
using ServiceDesk.Identity.Application;

namespace ServiceDesk.Identity.Infrastructure;

/// <remarks>
/// Every save runs in its own transaction, even a single INSERT (which EF Core would otherwise send alone). So every
/// save is the same shape on the wire, one batch inside a transaction, and a failed sign-in costs the same round trips
/// whether it only writes the audit entry (unknown email, lockout) or also counts the failure (wrong password).
/// </remarks>
internal sealed class IdentityUnitOfWork : IIdentityUnitOfWork
{
    private readonly IdentityDbContext _db;

    public IdentityUnitOfWork(IdentityDbContext db)
    {
        _db = db;
        _db.Database.AutoTransactionBehavior = AutoTransactionBehavior.Always;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);

    public async Task<bool> TrySaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            // SaveChanges rolled back. Start over from the database's values.
            foreach (var entry in _db.ChangeTracker.Entries().ToList())
            {
                if (entry.State == EntityState.Added)
                {
                    entry.State = EntityState.Detached;
                }
                else if (entry.State is EntityState.Modified or EntityState.Deleted)
                {
                    await entry.ReloadAsync(cancellationToken);
                }
            }

            return false;
        }
    }
}
