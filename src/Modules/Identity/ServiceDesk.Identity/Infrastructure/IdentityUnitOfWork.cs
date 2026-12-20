using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Identity.Application;
using ServiceDesk.Identity.Domain;

namespace ServiceDesk.Identity.Infrastructure;

internal sealed class IdentityUnitOfWork(IdentityDbContext db, TimeProvider time) : IIdentityUnitOfWork
{
    private const int _duplicateKeyRow = 2601; // Unique index.
    private const int _uniqueConstraint = 2627; // UNIQUE constraint.

    private static readonly string[] _uniqueUserIndexes = ["'IX_Users_NormalizedEmail'", "'IX_Users_NormalizedUserName'"];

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

    public bool IsDuplicateUser(Exception exception) =>
        exception is DbUpdateException { InnerException: SqlException { Number: _duplicateKeyRow or _uniqueConstraint } sql }
        && _uniqueUserIndexes.Any(index => sql.Message.Contains(index, StringComparison.Ordinal));

    public void DiscardChanges() => db.ChangeTracker.Clear();

    public async Task<bool> UpdateUnverifiedDisplayNameAsync(Guid account, string displayName, CancellationToken cancellationToken)
    {
        var name = DomainText.Required(displayName, User.DisplayNameMaxLength, nameof(displayName));
        var concurrencyStamp = Guid.NewGuid().ToString();
        var updated = await db.Users
            .Where(u => u.Id == account && !u.EmailConfirmed && u.IsActive)
            .ExecuteUpdateAsync(u => u.SetProperty(x => x.DisplayName, name).SetProperty(x => x.ConcurrencyStamp, concurrencyStamp), cancellationToken);
        return updated == 1;
    }

    public async Task<bool> CompleteRegistrationAsync(Guid account, string passwordHash, string validatedSecurityStamp, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(passwordHash);
        ArgumentException.ThrowIfNullOrEmpty(validatedSecurityStamp);
        var securityStamp = NewSecurityStamp();
        var concurrencyStamp = Guid.NewGuid().ToString();
        var updated = await db.Users
            .Where(u => u.Id == account && u.SecurityStamp == validatedSecurityStamp && !u.EmailConfirmed && u.IsActive)
            .ExecuteUpdateAsync(
                u => u.SetProperty(x => x.PasswordHash, passwordHash)
                    .SetProperty(x => x.EmailConfirmed, true)
                    .SetProperty(x => x.SecurityStamp, securityStamp)
                    .SetProperty(x => x.ConcurrencyStamp, concurrencyStamp)
                    // Failed sign-ins against the unfinished account (it had no password) must not carry
                    // over: only the link holder gets here, so starting the new account clean is safe.
                    .SetProperty(x => x.AccessFailedCount, 0)
                    .SetProperty(x => x.LockoutEnd, (DateTimeOffset?)null),
                cancellationToken);
        return updated == 1;
    }

    /// <summary>An opaque, unguessable stamp: 20 random bytes, as ASP.NET Core Identity uses (hex here, base32 there).</summary>
    private static string NewSecurityStamp() => Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(20));
}
