using ServiceDesk.Identity.Contracts;
using ServiceDesk.SharedKernel.Ids;

namespace ServiceDesk.Identity.Domain;

/// <summary>
/// An invitation to create an account (<c>identity.Invitations</c>, DATABASE §2, SECURITY §2.1): single use, valid
/// for 7 days (D-017). It holds only the SHA-256 of its token (<see cref="InvitationToken"/>); the raw token is
/// handed out once, by <see cref="IssueStaff"/> or <see cref="IssueRequester"/>, and never stored.
/// </summary>
internal sealed class Invitation
{
    public const int EmailMaxLength = User.EmailMaxLength;
    public const int RolesMaxLength = 100;

    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    // For EF Core.
    private Invitation()
    {
        Email = string.Empty;
        TokenHash = [];
    }

    private Invitation(string email, UserKind kind, string? roles, int? organizationId, byte[] tokenHash, Guid createdById, DateTime createdAt)
    {
        Email = email;
        Kind = kind;
        Roles = roles;
        OrganizationId = organizationId;
        TokenHash = tokenHash;
        CreatedById = createdById;
        CreatedAt = createdAt;
        ExpiresAt = createdAt + Lifetime;
    }

    public int Id { get; private set; }

    public string Email { get; private set; }

    public UserKind Kind { get; private set; }

    /// <summary>Comma-separated <see cref="StaffRole"/> names; staff invitations only.</summary>
    public string? Roles { get; private set; }

    /// <summary>A <c>directory.Organizations</c> ID (no foreign key) for an organization-member requester.</summary>
    public int? OrganizationId { get; private set; }

    /// <summary>SHA-256 of the token's bytes. Unique.</summary>
    public byte[] TokenHash { get; private set; }

    public DateTime ExpiresAt { get; private set; }

    public DateTime? AcceptedAt { get; private set; }

    public DateTime? RevokedAt { get; private set; }

    /// <summary>The inviting admin (<c>identity.Users</c>, same module, so a real foreign key).</summary>
    public Guid CreatedById { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public IReadOnlyList<StaffRole> StaffRoles =>
        Roles is null ? [] : [.. Roles.Split(',').Select(StaffRoleNames.Parse)];

    /// <summary>Invites a staff member with at least one role.</summary>
    public static IssuedInvitation IssueStaff(string email, IReadOnlyCollection<StaffRole> roles, UserId createdBy, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(roles);
        if (roles.Count == 0 || roles.Any(r => !Enum.IsDefined(r)))
        {
            throw new ArgumentException("A staff invitation needs at least one known role.", nameof(roles));
        }

        var names = string.Join(',', roles.Distinct().Order().Select(r => r.ToString()));
        return Issue(email, UserKind.Staff, names, organizationId: null, createdBy, time);
    }

    /// <summary>Invites a requester: an organization member, or a consumer when <paramref name="organizationId"/> is null.</summary>
    public static IssuedInvitation IssueRequester(string email, int? organizationId, UserId createdBy, TimeProvider time) =>
        Issue(email, UserKind.Requester, roles: null, organizationId, createdBy, time);

    private static IssuedInvitation Issue(string email, UserKind kind, string? roles, int? organizationId, UserId createdBy, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        var (token, hash) = InvitationToken.Generate();
        var invitation = new Invitation(
            DomainText.Required(email, EmailMaxLength, nameof(email)),
            kind,
            roles,
            organizationId,
            hash,
            createdBy.Value,
            time.GetUtcNow().UtcDateTime);
        return new IssuedInvitation(invitation, token);
    }
}

/// <summary>
/// A new invitation and its raw token, which exists only here: put it in the invitation email and drop it. Persist
/// <see cref="Invitation"/> only. The token is behind a method, so serializers, loggers and debuggers never show it.
/// </summary>
internal sealed class IssuedInvitation(Invitation invitation, string token)
{
    public Invitation Invitation { get; } = invitation;

    public string RevealToken() => token;

    public override string ToString() => nameof(IssuedInvitation);
}
