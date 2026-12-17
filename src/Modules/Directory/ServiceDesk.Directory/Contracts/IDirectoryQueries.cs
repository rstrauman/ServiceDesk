using ServiceDesk.SharedKernel.Ids;

namespace ServiceDesk.Directory.Contracts;

/// <summary>
/// Read-only Directory lookups for other modules (ARCHITECTURE §2.2). Every method takes a batch of IDs, so a
/// caller rendering a page makes one call instead of one per row. Duplicate IDs are ignored; an empty batch
/// returns an empty result without touching the database. Scoped (it uses the module's DbContext).
/// </summary>
public interface IDirectoryQueries
{
    /// <summary>
    /// The teams each user belongs to and leads. Every requested user has an entry; a user with no membership
    /// (or an unknown ID) gets <see cref="UserTeams.None"/>.
    /// </summary>
    Task<IReadOnlyDictionary<UserId, UserTeams>> GetTeamsOfUsersAsync(IReadOnlyCollection<UserId> userIds, CancellationToken cancellationToken);

    /// <summary>The requested teams, active or not. Unknown IDs are absent from the result.</summary>
    Task<IReadOnlyDictionary<TeamId, TeamSummary>> GetTeamsAsync(IReadOnlyCollection<TeamId> teamIds, CancellationToken cancellationToken);

    /// <summary>The requested organizations, active or not. Unknown IDs are absent from the result.</summary>
    Task<IReadOnlyDictionary<OrganizationId, OrganizationSummary>> GetOrganizationsAsync(IReadOnlyCollection<OrganizationId> organizationIds, CancellationToken cancellationToken);
}
