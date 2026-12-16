using Microsoft.AspNetCore.Http;

namespace ServiceDesk.SharedKernel.Http;

/// <summary>
/// Issues a fresh antiforgery token pair (API_CONTRACTS §1.2): the <c>HttpOnly</c> antiforgery cookie and the
/// <c>XSRF-TOKEN</c> cookie the SPA echoes in <c>X-XSRF-TOKEN</c>. Tokens are bound to the user, so login and
/// logout must reissue them.
/// </summary>
public interface IAntiforgeryTokenIssuer
{
    /// <summary>
    /// Appends new token cookies to the response for <see cref="HttpContext.User"/>. After sign-in or
    /// sign-out, set <c>HttpContext.User</c> to the new principal first: <c>SignInAsync</c> does not change it.
    /// </summary>
    void Reissue(HttpContext httpContext);
}
