using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using Microsoft.Net.Http.Headers;
using ServiceDesk.Identity.Application;

namespace ServiceDesk.Identity.Infrastructure.Sessions;

/// <summary>
/// B-012 (session fixation): before authentication, on a sign-in endpoint (<see cref="ReplacesSessionMetadata"/>),
/// takes the session cookie out of the request.
/// <para>
/// The cookie handler signs in by renewing the session it authenticated, when there is one: the new user's ticket
/// would go under the old cookie's key, so whoever knew that key would hold the new session. Without the cookie
/// there is nothing to renew, and the sign-in stores a new session under a new key. Signing out first, in the
/// endpoint, doesn't help: the handler keeps the old key and renews the deleted row.
/// </para>
/// <para>
/// The session is not ended here, before the antiforgery check, but by the endpoint (<see cref="IPreviousSession"/>):
/// a forged cross-site request can't sign anyone out. Until then the request's user is the previous session's, so the
/// XSRF token the SPA was given for that session still validates.
/// </para>
/// Runs after routing (it reads the endpoint's metadata) and before <c>UseAuthentication()</c>. Other endpoints pass
/// straight through; it needs no services until a sign-in request arrives.
/// </summary>
internal sealed class PreviousSessionMiddleware(RequestDelegate next)
{
    /// <summary>The claim in which the cookie handler keeps the session key when it uses a ticket store.</summary>
    private const string _sessionKeyClaimType = "Microsoft.AspNetCore.Authentication.Cookies-SessionId";

    public async Task InvokeAsync(HttpContext context)
    {
        if (context.GetEndpoint()?.Metadata.GetMetadata<ReplacesSessionMetadata>() is null)
        {
            await next(context);
            return;
        }

        var options = context.RequestServices.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(IdentityConstants.ApplicationScheme);
        var cookieName = options.Cookie.Name!;
        var cookie = options.CookieManager.GetRequestCookie(context, cookieName);
        if (string.IsNullOrEmpty(cookie))
        {
            await next(context);
            return;
        }

        RemoveCookie(context.Request, cookieName);

        var key = options.TicketDataFormat.Unprotect(cookie)?.Principal.FindFirstValue(_sessionKeyClaimType);
        if (key is not null
            && await context.RequestServices.GetRequiredService<SessionTicketStore>().FindAsync(key, context.RequestAborted) is { } previous)
        {
            context.User = previous.Principal;
        }

        context.Features.Set(new PreviousSessionFeature(key));
        await next(context);
    }

    /// <summary>
    /// Removes the cookie, and any chunks of it (<c>nameC1</c>, <c>nameC2</c>, ...), from the Cookie header. Names
    /// match without regard to case, as the framework's cookie collection (which the cookie handler reads) matches them.
    /// The header is rebuilt from that same parsed collection, so the two can't disagree about what the request sent.
    /// </summary>
    private static void RemoveCookie(HttpRequest request, string name)
    {
        var kept = request.Cookies
            .Where(c => !IsSessionCookie(c.Key, name))
            .Select(c => $"{c.Key}={Uri.EscapeDataString(c.Value)}")
            .ToArray();

        if (kept.Length == 0)
        {
            request.Headers.Remove(HeaderNames.Cookie);
        }
        else
        {
            request.Headers.Cookie = new StringValues(string.Join("; ", kept));
        }
    }

    private static bool IsSessionCookie(string cookieName, string name)
    {
        if (!cookieName.StartsWith(name, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var suffix = cookieName.AsSpan(name.Length);
        return suffix.IsEmpty
            || (suffix.Length > 1 && (suffix[0] is 'C' or 'c') && int.TryParse(suffix[1..], NumberStyles.None, CultureInfo.InvariantCulture, out _));
    }
}

/// <summary>The session key a sign-in request arrived with; null when its cookie couldn't be read.</summary>
internal sealed record PreviousSessionFeature(string? Key);

internal sealed class PreviousSession(SessionTicketStore store) : IPreviousSession
{
    public async Task<bool> EndAsync(HttpContext httpContext, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        if (httpContext.Features.Get<PreviousSessionFeature>() is not { } previous)
        {
            return false;
        }

        httpContext.Features.Set<PreviousSessionFeature?>(null);
        if (previous.Key is not null)
        {
            await store.RemoveAsync(previous.Key, cancellationToken);
        }

        httpContext.User = new ClaimsPrincipal(new ClaimsIdentity());
        return true;
    }
}
