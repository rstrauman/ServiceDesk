using Microsoft.EntityFrameworkCore;
using ServiceDesk.Directory.Contracts;
using ServiceDesk.SharedKernel.Ids;

namespace ServiceDesk.Directory.Infrastructure;

/// <summary>The <see cref="IDirectoryQueries"/> implementation: batch, read-only, no tracking.</summary>
internal sealed class DirectoryQueries(DirectoryDbContext db) : IDirectoryQueries
{
    /// <summary>IDs per round trip; keeps every query far below SQL Server's 2,100-parameter limit.</summary>
    internal const int BatchSize = 500;

    public async Task<IReadOnlyDictionary<UserId, UserTeams>> GetTeamsOfUsersAsync(IReadOnlyCollection<UserId> userIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        var memberships = new List<(UserId UserId, TeamId TeamId, bool IsLead)>();
        foreach (var batch in userIds.Distinct().Chunk(BatchSize))
        {
            var rows = await db.TeamMemberships.AsNoTracking()
                .Where(m => batch.Contains(m.UserId))
                .Select(m => new { m.UserId, m.TeamId, m.IsLead })
                .ToListAsync(cancellationToken);
            memberships.AddRange(rows.Select(r => (r.UserId, r.TeamId, r.IsLead)));
        }

        var byUser = memberships.ToLookup(m => m.UserId);
        return userIds.Distinct().ToDictionary(
            id => id,
            id => byUser[id] is var rows && rows.Any()
                ? new UserTeams(
                    [.. rows.Select(r => r.TeamId).OrderBy(t => t.Value)],
                    [.. rows.Where(r => r.IsLead).Select(r => r.TeamId).OrderBy(t => t.Value)])
                : UserTeams.None);
    }

    public async Task<IReadOnlyDictionary<TeamId, TeamSummary>> GetTeamsAsync(IReadOnlyCollection<TeamId> teamIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(teamIds);
        var result = new Dictionary<TeamId, TeamSummary>();
        foreach (var batch in teamIds.Distinct().Chunk(BatchSize))
        {
            var rows = await db.Teams.AsNoTracking()
                .Where(t => batch.Contains(t.Id))
                .Select(t => new TeamSummary(t.Id, t.Name, t.IsActive))
                .ToListAsync(cancellationToken);
            rows.ForEach(r => result.Add(r.Id, r));
        }

        return result;
    }

    public async Task<IReadOnlyDictionary<OrganizationId, OrganizationSummary>> GetOrganizationsAsync(IReadOnlyCollection<OrganizationId> organizationIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organizationIds);
        var result = new Dictionary<OrganizationId, OrganizationSummary>();
        foreach (var batch in organizationIds.Distinct().Chunk(BatchSize))
        {
            var rows = await db.Organizations.AsNoTracking()
                .Where(o => batch.Contains(o.Id))
                .Select(o => new OrganizationSummary(o.Id, o.Name, o.Type, o.IsActive))
                .ToListAsync(cancellationToken);
            rows.ForEach(r => result.Add(r.Id, r));
        }

        return result;
    }
}
