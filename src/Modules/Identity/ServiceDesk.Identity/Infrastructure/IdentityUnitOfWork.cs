using Microsoft.EntityFrameworkCore;
using ServiceDesk.Identity.Application;

namespace ServiceDesk.Identity.Infrastructure;

internal sealed class IdentityUnitOfWork(IdentityDbContext db, TimeProvider time) : IIdentityUnitOfWork
{
    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    public async Task SaveFailedLoginAsync(Guid? accountToCount, LockoutPolicy policy, Action<bool> addAuditEntries, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(addAuditEntries);
        ArgumentOutOfRangeException.ThrowIfLessThan(policy.MaxFailedAttempts, 1);

        var id = accountToCount ?? Guid.Empty; // No account has the empty GUID: the UPDATE matches no row.
        var now = time.GetUtcNow();
        var lockoutEnd = now.Add(policy.Duration);
        var max = policy.MaxFailedAttempts;

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // UserManager.AccessFailedAsync's rule, in one statement (the SET expressions read the row before the update).
        // A new concurrency stamp, as Identity's store sets on every update, so an entity loaded before this fails to
        // save rather than overwrite the count.
        var lockedNow = await db.Database.SqlQuery<bool>(
            $"""
            UPDATE [identity].[Users]
            SET [AccessFailedCount] = CASE WHEN [AccessFailedCount] + 1 >= {max} THEN 0 ELSE [AccessFailedCount] + 1 END,
                [LockoutEnd] = CASE WHEN [AccessFailedCount] + 1 >= {max} THEN {lockoutEnd} ELSE [LockoutEnd] END,
                [ConcurrencyStamp] = LOWER(CONVERT(nvarchar(36), NEWID()))
            OUTPUT CAST(CASE WHEN deleted.[AccessFailedCount] + 1 >= {max} AND deleted.[LockoutEnabled] = 1 THEN 1 ELSE 0 END AS bit) AS [Value]
            WHERE [Id] = {id} AND ([LockoutEnabled] = 0 OR [LockoutEnd] IS NULL OR [LockoutEnd] <= {now})
            """).ToListAsync(cancellationToken);

        addAuditEntries(lockedNow is [true]);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task SaveLoginAsync(Guid account, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var stamp = Guid.NewGuid().ToString();

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Users
            .Where(u => u.Id == account)
            .ExecuteUpdateAsync(
                u => u.SetProperty(x => x.LastLoginAt, now).SetProperty(x => x.AccessFailedCount, 0).SetProperty(x => x.ConcurrencyStamp, stamp),
                cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
