using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Identity.Application;
using ServiceDesk.SharedKernel.Ids;

namespace ServiceDesk.Identity.Infrastructure.Sessions;

internal sealed class UserSessions(IdentityDbContext db, TimeProvider time) : IUserSessions
{
    public Task<int> EndAllAsync(UserId user, ClaimsPrincipal? keep, CancellationToken cancellationToken)
    {
        var sessions = db.Sessions.Where(s => s.UserId == user.Value);
        var keepId = keep?.FindFirstValue(SessionPolicy.SessionIdClaimType) is { Length: 64 } hex ? Convert.FromHexString(hex) : null;
        if (keepId is not null)
        {
            sessions = sessions.Where(s => s.Id != keepId);
        }

        return sessions.ExecuteDeleteAsync(cancellationToken);
    }

    public Task<int> DeleteExpiredAsync(CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow().UtcDateTime;
        return db.Sessions.Where(s => s.ExpiresAt <= now).ExecuteDeleteAsync(cancellationToken);
    }
}
