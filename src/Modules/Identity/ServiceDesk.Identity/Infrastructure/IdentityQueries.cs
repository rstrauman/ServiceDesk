using Microsoft.EntityFrameworkCore;
using ServiceDesk.Identity.Contracts;
using ServiceDesk.SharedKernel.Ids;

namespace ServiceDesk.Identity.Infrastructure;

/// <summary>The <see cref="IIdentityQueries"/> implementation: batch, read-only, no tracking.</summary>
internal sealed class IdentityQueries(IdentityDbContext db) : IIdentityQueries
{
    /// <summary>IDs per round trip; keeps every query far below SQL Server's 2,100-parameter limit.</summary>
    internal const int BatchSize = 500;

    public async Task<IReadOnlyDictionary<UserId, UserSummary>> GetUsersAsync(IReadOnlyCollection<UserId> userIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        var result = new Dictionary<UserId, UserSummary>();
        foreach (var batch in userIds.Select(id => id.Value).Distinct().Chunk(BatchSize))
        {
            var rows = await db.Users.AsNoTracking()
                .Where(u => batch.Contains(u.Id))
                .Select(u => new { u.Id, u.DisplayName, u.Kind, u.IsActive })
                .ToListAsync(cancellationToken);
            rows.ForEach(r => result.Add(new UserId(r.Id), new UserSummary(new UserId(r.Id), r.DisplayName, r.Kind, r.IsActive)));
        }

        return result;
    }

    public async Task<IReadOnlyDictionary<UserId, int?>> GetOrganizationsOfUsersAsync(IReadOnlyCollection<UserId> userIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        var result = new Dictionary<UserId, int?>();
        foreach (var batch in userIds.Select(id => id.Value).Distinct().Chunk(BatchSize))
        {
            var rows = await db.Users.AsNoTracking()
                .Where(u => batch.Contains(u.Id))
                .Select(u => new { u.Id, u.OrganizationId })
                .ToListAsync(cancellationToken);
            rows.ForEach(r => result.Add(new UserId(r.Id), r.OrganizationId));
        }

        return result;
    }
}
