using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using ServiceDesk.Identity.Application;
using ServiceDesk.Identity.Infrastructure.Sessions;
using ServiceDesk.SharedKernel.Http;

namespace ServiceDesk.Identity.Infrastructure;

/// <summary>
/// The Identity application cookie (SECURITY §1, §2.2; D-013, D-022): <c>__Host-sd-session</c>, <c>HttpOnly</c>,
/// <c>Secure</c>, <c>SameSite=Strict</c>, <c>Path=/</c>, no <c>Domain</c>; 8-hour sliding expiration. The API never
/// redirects to a login page: a missing session is <c>401 unauthenticated</c>, a refused one <c>403 forbidden</c>.
/// </summary>
internal static class SessionCookie
{
    public static void Configure(CookieAuthenticationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        options.Cookie.Name = SessionPolicy.CookieName;
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.Path = "/";
        options.Cookie.Domain = null;
        options.Cookie.IsEssential = true;

        options.ExpireTimeSpan = SessionPolicy.IdleTimeout;
        options.SlidingExpiration = true;
        options.CookieManager = new SessionLifetimeCookieManager(new ChunkingCookieManager());

        options.Events.OnRedirectToLogin = context => ApiProblem.Create(ProblemCodes.Unauthenticated).ExecuteAsync(context.HttpContext);
        options.Events.OnRedirectToAccessDenied = context => ApiProblem.Create(ProblemCodes.Forbidden).ExecuteAsync(context.HttpContext);

        // Only reached on Identity's default /Account/* paths, which don't exist here; never redirect anyway.
        options.Events.OnRedirectToLogout = _ => Task.CompletedTask;
        options.Events.OnRedirectToReturnUrl = _ => Task.CompletedTask;
    }
}
