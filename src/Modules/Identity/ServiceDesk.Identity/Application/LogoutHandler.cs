using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using ServiceDesk.Identity.Domain;
using ServiceDesk.SharedKernel.Ids;

namespace ServiceDesk.Identity.Application;

/// <summary>Audits a sign-out (SECURITY §3, D-052). Only reached with a valid session; the endpoint requires one.</summary>
internal sealed class LogoutHandler(UserManager<User> users, IAuthAuditWriter audit, IIdentityUnitOfWork unitOfWork)
{
    public async Task HandleAsync(ClaimsPrincipal principal, IPAddress? ipAddress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        if (Guid.TryParse(users.GetUserId(principal), out var userId))
        {
            audit.Logout(new UserId(userId), ipAddress);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
    }
}
