namespace ServiceDesk.Identity.Application;

/// <summary>Saves the Identity module's pending changes (audit entries included) in one transaction.</summary>
internal interface IIdentityUnitOfWork
{
    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Saves a failed sign-in in one transaction, with the same statements whatever the failure (no enumeration by
    /// timing): one atomic UPDATE that counts the failure against <paramref name="accountToCount"/> unless it is locked
    /// out (at <see cref="LockoutPolicy.MaxFailedAttempts"/> it locks the account and the count starts again), then
    /// the audit entries <paramref name="addAuditEntries"/> adds, told whether this attempt locked the account.
    /// <para>
    /// With no account to count (unknown email, a right password that may not sign in) the same UPDATE runs and
    /// matches no row, as the dummy hash verification stands in for a real one. Being atomic, it never conflicts with
    /// a concurrent attempt: every failure is counted exactly once, and the lockout happens exactly once.
    /// </para>
    /// </summary>
    Task SaveFailedLoginAsync(Guid? accountToCount, LockoutPolicy policy, Action<bool> addAuditEntries, CancellationToken cancellationToken);

    /// <summary>
    /// Saves a successful sign-in in one transaction: one atomic UPDATE of <c>LastLoginAt</c> (UTC) that clears the
    /// failure count, then the pending audit entries. It never conflicts with a concurrent attempt.
    /// </summary>
    Task SaveLoginAsync(Guid account, CancellationToken cancellationToken);
}

/// <summary>The SECURITY §2.2 lockout rule, as configured in Identity's options.</summary>
internal sealed record LockoutPolicy(int MaxFailedAttempts, TimeSpan Duration);
