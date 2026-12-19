using Microsoft.AspNetCore.Http;

namespace ServiceDesk.Identity.Application;

/// <summary>
/// The session a sign-in request arrived with (B-012, session fixation). A sign-in never continues it: its cookie is
/// set aside before authentication, so the new sign-in is stored under a new key, and the sign-in ends it. Policy: any
/// sign-in attempt that reaches the endpoint ends the session it arrived with, whatever its outcome (a failed attempt
/// leaves the browser signed out), so a browser never holds one user's session while another user signs in.
/// </summary>
internal interface IPreviousSession
{
    /// <summary>
    /// Ends the session the request arrived with, if any: deletes its row and makes the request anonymous.
    /// </summary>
    /// <returns>Whether the request carried a session cookie (valid or not), which the caller then replaces or clears.</returns>
    Task<bool> EndAsync(HttpContext httpContext, CancellationToken cancellationToken);
}

/// <summary>
/// Endpoint metadata for a sign-in: the request's session cookie is set aside before authentication, and the endpoint
/// ends that session with <see cref="IPreviousSession"/>.
/// </summary>
internal sealed class ReplacesSessionMetadata
{
    public static readonly ReplacesSessionMetadata Instance = new();

    private ReplacesSessionMetadata()
    {
    }
}
