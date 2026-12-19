using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using ServiceDesk.Identity.Application;

namespace ServiceDesk.Identity.Infrastructure.Sessions;

internal static class SessionPrincipal
{
    /// <summary>
    /// The security stamp validator rebuilds the principal from the database every revalidation, which drops the
    /// session ID claim. Copied over, so the request still knows its own session (e.g. to keep it in
    /// <see cref="IUserSessions.EndAllAsync"/>).
    /// </summary>
    public static Task KeepSessionId(SecurityStampRefreshingPrincipalContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var sessionId = context.CurrentPrincipal?.FindFirst(SessionPolicy.SessionIdClaimType);
        if (sessionId is not null
            && context.NewPrincipal?.Identity is ClaimsIdentity identity
            && !context.NewPrincipal.HasClaim(c => c.Type == SessionPolicy.SessionIdClaimType))
        {
            identity.AddClaim(new Claim(sessionId.Type, sessionId.Value));
        }

        return Task.CompletedTask;
    }
}
