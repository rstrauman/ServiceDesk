using Microsoft.AspNetCore.Identity;
using ServiceDesk.Identity.Contracts;

namespace ServiceDesk.Identity.Domain;

/// <summary>
/// An account (<c>identity.Users</c>, DATABASE §2): the ASP.NET Core Identity user plus the profile. The key stays a
/// raw <see cref="Guid"/> inside Identity, because ASP.NET Core Identity converts keys to and from strings; other
/// modules see it as <c>UserId</c> through the Contracts. Never hard-deleted, only deactivated (D-015).
/// </summary>
internal sealed class User : IdentityUser<Guid>
{
    public const int DisplayNameMaxLength = 100;

    /// <summary>The ASP.NET Core Identity column length for user names and emails.</summary>
    public const int EmailMaxLength = 256;

    // For EF Core.
    private User() => DisplayName = string.Empty;

    private User(string email, string displayName, UserKind kind, int? organizationId, DateTime createdAt)
    {
        UserName = email;
        Email = email;
        DisplayName = displayName;
        Kind = kind;
        OrganizationId = organizationId;
        IsActive = true;
        CreatedAt = createdAt;
    }

    public string DisplayName { get; private set; }

    public UserKind Kind { get; private set; }

    /// <summary>
    /// A <c>directory.Organizations</c> ID (no foreign key, D-021). Always null for staff (D-009, enforced by a CHECK);
    /// null for consumer requesters.
    /// </summary>
    public int? OrganizationId { get; private set; }

    public bool IsActive { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public DateTime? DeactivatedAt { get; private set; }

    public DateTime? LastLoginAt { get; private set; }

    /// <summary>
    /// Records a successful sign-in (DATABASE §2 <c>LastLoginAt</c>, UTC) and clears the failed-attempt count
    /// (SECURITY §2.2).
    /// </summary>
    public void RecordLogin(TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        LastLoginAt = time.GetUtcNow().UtcDateTime;
        AccessFailedCount = 0;
        RenewConcurrencyStamp();
    }

    /// <summary>
    /// Counts a failed sign-in (SECURITY §2.2) the way ASP.NET Core Identity's <c>UserManager.AccessFailedAsync</c>
    /// does: the attempt that reaches <paramref name="maxFailedAttempts"/> locks the account until now plus
    /// <paramref name="lockoutDuration"/> and starts the count again. A lockout only applies to an account with
    /// <c>LockoutEnabled</c>. Changes the entity only; the caller saves it with the audit entry, in one round trip.
    /// </summary>
    public void RecordFailedLogin(int maxFailedAttempts, TimeSpan lockoutDuration, TimeProvider time)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxFailedAttempts, 1);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(lockoutDuration, TimeSpan.Zero);
        ArgumentNullException.ThrowIfNull(time);

        AccessFailedCount++;
        if (AccessFailedCount >= maxFailedAttempts)
        {
            LockoutEnd = time.GetUtcNow().Add(lockoutDuration);
            AccessFailedCount = 0;
        }

        RenewConcurrencyStamp();
    }

    /// <summary>
    /// A new concurrency stamp, as Identity's store sets on every update: a concurrent change to the same account then
    /// fails to save (and is retried) instead of silently overwriting this one.
    /// </summary>
    private void RenewConcurrencyStamp() => ConcurrencyStamp = Guid.NewGuid().ToString();

    /// <summary>A staff account; its roles are assigned separately.</summary>
    public static User CreateStaff(string email, string displayName, TimeProvider time) =>
        Create(email, displayName, UserKind.Staff, organizationId: null, time);

    /// <summary>A requester: a consumer (<paramref name="organizationId"/> null) or an organization member.</summary>
    public static User CreateRequester(string email, string displayName, int? organizationId, TimeProvider time) =>
        Create(email, displayName, UserKind.Requester, organizationId, time);

    private static User Create(string email, string displayName, UserKind kind, int? organizationId, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        return new User(
            DomainText.Required(email, EmailMaxLength, nameof(email)),
            DomainText.Required(displayName, DisplayNameMaxLength, nameof(displayName)),
            kind,
            organizationId,
            time.GetUtcNow().UtcDateTime);
    }
}
