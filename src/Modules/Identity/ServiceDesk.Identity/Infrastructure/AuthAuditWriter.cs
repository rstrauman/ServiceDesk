using System.Net;
using ServiceDesk.Identity.Application;
using ServiceDesk.Identity.Domain;
using ServiceDesk.SharedKernel.Ids;

namespace ServiceDesk.Identity.Infrastructure;

/// <summary>Adds audit entries to the Identity unit of work; the caller saves.</summary>
internal sealed class AuthAuditWriter(IdentityDbContext db, TimeProvider time, AuditEmailHashKey emailHashKey) : IAuthAuditWriter
{
    public AuthAuditEntry LoginSucceeded(UserId user, IPAddress? ipAddress) =>
        Add(AuthAuditEventType.LoginSucceeded, actor: user, target: user, ipAddress);

    public AuthAuditEntry LoginFailed(UserId user, IPAddress? ipAddress) =>
        Add(AuthAuditEventType.LoginFailed, actor: null, target: user, ipAddress);

    public AuthAuditEntry LoginFailedForUnknownEmail(string attemptedEmail, IPAddress? ipAddress) =>
        Add(AuthAuditEventType.LoginFailed, actor: null, target: null, ipAddress, UnknownEmailDetails.For(attemptedEmail, emailHashKey));

    public AuthAuditEntry LockedOut(UserId user, IPAddress? ipAddress) =>
        Add(AuthAuditEventType.LockedOut, actor: null, target: user, ipAddress);

    public AuthAuditEntry Logout(UserId user, IPAddress? ipAddress) =>
        Add(AuthAuditEventType.Logout, actor: user, target: user, ipAddress);

    public AuthAuditEntry PasswordResetRequested(UserId user, IPAddress? ipAddress) =>
        Add(AuthAuditEventType.PasswordResetRequested, actor: null, target: user, ipAddress);

    public AuthAuditEntry PasswordResetCompleted(UserId user, IPAddress? ipAddress) =>
        Add(AuthAuditEventType.PasswordResetCompleted, actor: user, target: user, ipAddress);

    public AuthAuditEntry InvitationSent(UserId admin, int invitationId, IPAddress? ipAddress) =>
        Add(AuthAuditEventType.InvitationSent, actor: admin, target: null, ipAddress, new InvitationDetails(invitationId));

    public AuthAuditEntry InvitationAccepted(UserId newUser, int invitationId, IPAddress? ipAddress) =>
        Add(AuthAuditEventType.InvitationAccepted, actor: newUser, target: newUser, ipAddress, new InvitationDetails(invitationId));

    public AuthAuditEntry RoleChanged(UserId admin, UserId target, IReadOnlyCollection<StaffRole> oldRoles, IReadOnlyCollection<StaffRole> newRoles, IPAddress? ipAddress)
    {
        ArgumentNullException.ThrowIfNull(oldRoles);
        ArgumentNullException.ThrowIfNull(newRoles);
        return Add(
            AuthAuditEventType.RoleChanged,
            admin,
            target,
            ipAddress,
            new RoleChangeDetails([.. oldRoles.Distinct().Order()], [.. newRoles.Distinct().Order()]));
    }

    public AuthAuditEntry UserDeactivated(UserId admin, UserId target, IPAddress? ipAddress) =>
        Add(AuthAuditEventType.UserDeactivated, admin, target, ipAddress);

    public AuthAuditEntry UserReactivated(UserId admin, UserId target, IPAddress? ipAddress) =>
        Add(AuthAuditEventType.UserReactivated, admin, target, ipAddress);

    private AuthAuditEntry Add(AuthAuditEventType eventType, UserId? actor, UserId? target, IPAddress? ipAddress, AuthAuditDetails? details = null)
    {
        var entry = AuthAuditEntry.Create(eventType, actor, target, ipAddress, details, time);
        db.AuthAuditLog.Add(entry);
        return entry;
    }
}
