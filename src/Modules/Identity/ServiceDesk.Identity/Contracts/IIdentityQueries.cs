using ServiceDesk.SharedKernel.Ids;

namespace ServiceDesk.Identity.Contracts;

/// <summary>
/// Read-only Identity lookups for other modules (ARCHITECTURE §2.2). Every method takes a batch of IDs, so a caller
/// rendering a page makes one call instead of one per row. Duplicate IDs are ignored; an empty batch returns an empty
/// result without touching the database. Unknown IDs are absent from the result. Scoped (it uses the module's
/// DbContext).
/// </summary>
public interface IIdentityQueries
{
    /// <summary>The requested users' display names, kinds and active states, deactivated users included.</summary>
    Task<IReadOnlyDictionary<UserId, UserSummary>> GetUsersAsync(IReadOnlyCollection<UserId> userIds, CancellationToken cancellationToken);

    /// <summary>
    /// The organization of each requested user: a <c>directory.Organizations</c> ID (no foreign key, D-021), or
    /// <see langword="null"/> for staff and for consumer requesters, who belong to no organization.
    /// </summary>
    Task<IReadOnlyDictionary<UserId, int?>> GetOrganizationsOfUsersAsync(IReadOnlyCollection<UserId> userIds, CancellationToken cancellationToken);
}
