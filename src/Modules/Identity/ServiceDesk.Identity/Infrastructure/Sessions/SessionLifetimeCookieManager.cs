using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;

namespace ServiceDesk.Identity.Infrastructure.Sessions;

/// <summary>
/// D-053: a persistent session cookie never outlives its session. The cookie handler sets a renewed persistent
/// cookie's <c>Expires</c> to now plus the remember-me span; this caps it at the session's absolute limit, which
/// <see cref="SessionTicketStore"/> records on the request when it stores or reads the session. Otherwise the
/// framework's chunking cookie manager does the work.
/// </summary>
internal sealed class SessionLifetimeCookieManager(ICookieManager inner) : ICookieManager
{
    public static void SetLimit(HttpContext? httpContext, DateTime limitUtc) =>
        httpContext?.Features.Set(new SessionLimitFeature(limitUtc));

    public static DateTime? GetLimit(HttpContext? httpContext) =>
        httpContext?.Features.Get<SessionLimitFeature>()?.LimitUtc;

    public string? GetRequestCookie(HttpContext context, string key) => inner.GetRequestCookie(context, key);

    public void AppendResponseCookie(HttpContext context, string key, string? value, CookieOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.Expires is { } expires && GetLimit(context) is { } limit && expires > limit)
        {
            options.Expires = new DateTimeOffset(limit, TimeSpan.Zero);
        }

        inner.AppendResponseCookie(context, key, value, options);
    }

    public void DeleteCookie(HttpContext context, string key, CookieOptions options) => inner.DeleteCookie(context, key, options);

    private sealed record SessionLimitFeature(DateTime LimitUtc);
}
