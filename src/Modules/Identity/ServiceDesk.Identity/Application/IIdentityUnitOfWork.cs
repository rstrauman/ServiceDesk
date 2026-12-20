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

    /// <summary>
    /// Whether <paramref name="exception"/>, thrown while saving a new user, is SQL Server rejecting a second account
    /// with the same email or user name (the unique indexes on <c>NormalizedEmail</c> and <c>NormalizedUserName</c>):
    /// a concurrent registration of the same address got there first.
    /// </summary>
    bool IsDuplicateUser(Exception exception);

    /// <summary>Drops every pending change (e.g. a user whose INSERT failed), so nothing retries it.</summary>
    void DiscardChanges();

    /// <summary>
    /// D-054: re-registering an unverified, active account takes the newest display name (not a credential). One atomic
    /// UPDATE with a new concurrency stamp; the password and security stamp are never touched here, so earlier links
    /// keep working until they expire.
    /// </summary>
    /// <returns><see langword="false"/> when the account is verified or deactivated, and nothing changed.</returns>
    Task<bool> UpdateUnverifiedDisplayNameAsync(Guid account, string displayName, CancellationToken cancellationToken);

    /// <summary>
    /// D-054: finishes a registration from its link in one atomic UPDATE. Sets the password hash, confirms the email
    /// and rotates the security stamp (so the link, and every other one, is used up) and the concurrency stamp, but
    /// only while the account is still unverified, active and has <paramref name="validatedSecurityStamp"/>, the stamp
    /// the token was checked against. A concurrent finish or stamp change in between makes it match no row.
    /// </summary>
    /// <returns><see langword="false"/> when no row matched, and nothing changed.</returns>
    Task<bool> CompleteRegistrationAsync(Guid account, string passwordHash, string validatedSecurityStamp, CancellationToken cancellationToken);
}

/// <summary>The SECURITY §2.2 lockout rule, as configured in Identity's options.</summary>
internal sealed record LockoutPolicy(int MaxFailedAttempts, TimeSpan Duration);
