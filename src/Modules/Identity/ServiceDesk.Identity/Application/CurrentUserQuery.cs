using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using ServiceDesk.Directory.Contracts;
using ServiceDesk.Identity.Contracts;
using ServiceDesk.Identity.Domain;
using ServiceDesk.SharedKernel.Ids;

namespace ServiceDesk.Identity.Application;

/// <summary>An active team the signed-in user belongs to, and whether they lead it.</summary>
internal sealed record CurrentUserTeam(int Id, string Name, bool IsLead);

/// <summary>
/// The signed-in user (API_CONTRACTS §2 <c>GET /api/auth/me</c>, also the <c>login</c> response). <c>Roles</c> are
/// role names (<c>Agent</c>, <c>TeamLead</c>, <c>Admin</c>); a requester has none. <c>OrganizationId</c> is null for
/// staff and for consumer requesters.
/// </summary>
internal sealed record CurrentUser(
    Guid Id,
    string Email,
    string DisplayName,
    UserKind Kind,
    IReadOnlyList<string> Roles,
    int? OrganizationId,
    IReadOnlyList<CurrentUserTeam> Teams);

/// <summary>Builds <see cref="CurrentUser"/>: the profile and roles from Identity, the teams through Directory's contract.</summary>
internal sealed class CurrentUserQuery(UserManager<User> users, IDirectoryQueries directory)
{
    /// <summary>The user the session belongs to, or <see langword="null"/> if it no longer exists or is deactivated.</summary>
    public async Task<CurrentUser?> ForPrincipalAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);

        // Revalidation signs a deactivated user out within 5 minutes; this closes the gap for /me itself.
        var user = await users.GetUserAsync(principal);
        return user is { IsActive: true } ? await ForUserAsync(user, cancellationToken) : null;
    }

    public async Task<CurrentUser> ForUserAsync(User user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        var roles = (await users.GetRolesAsync(user)).Order(StringComparer.Ordinal).ToList();
        var teams = user.Kind == UserKind.Staff ? await TeamsAsync(new UserId(user.Id), cancellationToken) : [];
        return new CurrentUser(user.Id, user.Email!, user.DisplayName, user.Kind, roles, user.OrganizationId, teams);
    }

    /// <summary>Active teams only, by name.</summary>
    private async Task<List<CurrentUserTeam>> TeamsAsync(UserId userId, CancellationToken cancellationToken)
    {
        var memberships = (await directory.GetTeamsOfUsersAsync([userId], cancellationToken)).GetValueOrDefault(userId, UserTeams.None);
        if (memberships.MemberOf.Count == 0)
        {
            return [];
        }

        var teams = await directory.GetTeamsAsync(memberships.MemberOf, cancellationToken);
        return
        [
            .. memberships.MemberOf
                .Select(id => teams.GetValueOrDefault(id))
                .OfType<TeamSummary>()
                .Where(t => t.IsActive)
                .Select(t => new CurrentUserTeam(t.Id.Value, t.Name, memberships.LeadOf.Contains(t.Id)))
                .OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(t => t.Id),
        ];
    }
}
