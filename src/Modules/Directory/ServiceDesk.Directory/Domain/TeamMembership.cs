using ServiceDesk.Directory.Contracts;
using ServiceDesk.SharedKernel.Ids;

namespace ServiceDesk.Directory.Domain;

/// <summary>
/// A user's membership of a team (<c>directory.TeamMemberships</c>, DATABASE §3). <see cref="UserId"/> points to
/// <c>identity.Users</c> without a foreign key (D-021). The application rules (an Agent is in at least one team;
/// <see cref="IsLead"/> needs the TeamLead role) belong to the admin use cases (B-018).
/// </summary>
internal sealed class TeamMembership
{
    private TeamMembership(TeamId teamId, UserId userId, bool isLead, DateTime addedAt)
    {
        TeamId = teamId;
        UserId = userId;
        IsLead = isLead;
        AddedAt = addedAt;
    }

    public TeamId TeamId { get; private set; }

    public UserId UserId { get; private set; }

    /// <summary>Team Lead of this team (V-3).</summary>
    public bool IsLead { get; private set; }

    public DateTime AddedAt { get; private set; }

    public static TeamMembership Create(TeamId teamId, UserId userId, bool isLead, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        if (teamId.Value <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(teamId), teamId, "The team must exist.");
        }

        if (userId.Value == Guid.Empty)
        {
            throw new ArgumentOutOfRangeException(nameof(userId), userId, "The user must exist.");
        }

        return new TeamMembership(teamId, userId, isLead, time.GetUtcNow().UtcDateTime);
    }
}
