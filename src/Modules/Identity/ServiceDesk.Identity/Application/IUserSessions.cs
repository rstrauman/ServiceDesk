using System.Security.Claims;
using ServiceDesk.SharedKernel.Ids;

namespace ServiceDesk.Identity.Application;

/// <summary>
/// The server-side sessions of users (D-052). For password change (B-015), role change and deactivation (admin stories),
/// which must end the user's other sessions (SECURITY §2.2).
/// </summary>
internal interface IUserSessions
{
    /// <summary>Ends every session of <paramref name="user"/>, except the one <paramref name="keep"/> belongs to, if given.</summary>
    /// <param name="keep">The caller's own principal (<c>HttpContext.User</c>), to stay signed in on this device.</param>
    /// <returns>The number of sessions ended.</returns>
    Task<int> EndAllAsync(UserId user, ClaimsPrincipal? keep, CancellationToken cancellationToken);

    /// <summary>Deletes sessions whose <c>ExpiresAt</c> has passed.</summary>
    /// <returns>The number deleted.</returns>
    Task<int> DeleteExpiredAsync(CancellationToken cancellationToken);
}
