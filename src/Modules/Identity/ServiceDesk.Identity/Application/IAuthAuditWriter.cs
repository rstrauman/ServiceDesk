using System.Net;
using ServiceDesk.Identity.Domain;
using ServiceDesk.SharedKernel.Ids;

namespace ServiceDesk.Identity.Application;

/// <summary>
/// Records SECURITY §3 events in <c>identity.AuthAuditLog</c>. One method per event, with typed arguments only:
/// there is no free-text parameter, so a password or token can't be written by mistake. Each call adds the entry to
/// the module's unit of work; the caller's <c>SaveChanges</c> stores it in the same transaction as the change it
/// records.
/// </summary>
internal interface IAuthAuditWriter
{
    AuthAuditEntry LoginSucceeded(UserId user, IPAddress? ipAddress);

    AuthAuditEntry LoginFailed(UserId user, IPAddress? ipAddress);

    /// <summary>A failed login for an email with no account: no target user, and only the email's keyed hash (D-049).</summary>
    AuthAuditEntry LoginFailedForUnknownEmail(string attemptedEmail, IPAddress? ipAddress);

    AuthAuditEntry LockedOut(UserId user, IPAddress? ipAddress);

    /// <summary>A signed-in user signed out (D-052).</summary>
    AuthAuditEntry Logout(UserId user, IPAddress? ipAddress);

    AuthAuditEntry PasswordResetRequested(UserId user, IPAddress? ipAddress);

    AuthAuditEntry PasswordResetCompleted(UserId user, IPAddress? ipAddress);

    AuthAuditEntry InvitationSent(UserId admin, int invitationId, IPAddress? ipAddress);

    AuthAuditEntry InvitationAccepted(UserId newUser, int invitationId, IPAddress? ipAddress);

    AuthAuditEntry RoleChanged(UserId admin, UserId target, IReadOnlyCollection<StaffRole> oldRoles, IReadOnlyCollection<StaffRole> newRoles, IPAddress? ipAddress);

    AuthAuditEntry UserDeactivated(UserId admin, UserId target, IPAddress? ipAddress);

    AuthAuditEntry UserReactivated(UserId admin, UserId target, IPAddress? ipAddress);
}
