namespace ServiceDesk.Directory.Contracts;

/// <summary>Whether an organization is the provider itself or a customer (DATABASE §3).</summary>
public enum OrganizationType
{
    Internal,
    External,
}

/// <summary>A team, active or not.</summary>
public sealed record TeamSummary(TeamId Id, string Name, bool IsActive);

/// <summary>An organization, active or not.</summary>
public sealed record OrganizationSummary(OrganizationId Id, string Name, OrganizationType Type, bool IsActive);

/// <summary>
/// A user's team memberships. <see cref="MemberOf"/> holds every team the user belongs to, including those they
/// lead; <see cref="LeadOf"/> is the subset where they are Team Lead (V-3). Both are sorted by ID and include
/// inactive teams: callers that care look the teams up with <see cref="IDirectoryQueries.GetTeamsAsync"/>.
/// </summary>
public sealed record UserTeams(IReadOnlyList<TeamId> MemberOf, IReadOnlyList<TeamId> LeadOf)
{
    public static UserTeams None { get; } = new([], []);
}
