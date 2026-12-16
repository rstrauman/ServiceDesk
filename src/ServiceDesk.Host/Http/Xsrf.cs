using Microsoft.AspNetCore.Antiforgery;
using Microsoft.Extensions.Primitives;
using ServiceDesk.SharedKernel.Http;

namespace ServiceDesk.Host.Http;

/// <summary>Antiforgery for the SPA (API_CONTRACTS §1.2, SECURITY §1): cookie <c>XSRF-TOKEN</c>, header <c>X-XSRF-TOKEN</c>.</summary>
internal static class Xsrf
{
    public const string RequestCookieName = "XSRF-TOKEN";
    public const string HeaderName = "X-XSRF-TOKEN";
    public const string CookieName = ".ServiceDesk.Antiforgery";

    public static void Configure(AntiforgeryOptions options)
    {
        options.HeaderName = HeaderName;
        options.Cookie.Name = CookieName;
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.Path = "/";

        // The cookie policy forces Secure on every cookie. "Always" here would also make antiforgery throw for
        // plain-HTTP requests (the local Host on http://localhost, D-023), so the policy does the enforcing.
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;

        // The security headers send X-Frame-Options: DENY on every response.
        options.SuppressXFrameOptionsHeader = true;
    }

    public static bool IsSafe(string method) =>
        HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method) || HttpMethods.IsTrace(method);
}

internal sealed class AntiforgeryTokenIssuer(IAntiforgery antiforgery) : IAntiforgeryTokenIssuer
{
    public void Reissue(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        var tokens = antiforgery.GetAndStoreTokens(httpContext);
        httpContext.Response.Cookies.Append(Xsrf.RequestCookieName, tokens.RequestToken!, new CookieOptions
        {
            HttpOnly = false, // The SPA reads it and echoes it in X-XSRF-TOKEN.
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = "/",
            IsEssential = true,
        });
    }
}

/// <summary>
/// Runs for <c>/api</c> after routing. Safe requests get a token pair when either cookie is missing (so the
/// SPA has one before its first unsafe call, even from a 401). Every other method must carry a valid
/// <c>X-XSRF-TOKEN</c> header, whatever the endpoint or content type, or gets <c>400 antiforgery-failed</c>
/// with a fresh token pair so the SPA can retry.
/// </summary>
internal sealed class AntiforgeryMiddleware(RequestDelegate next, IAntiforgery antiforgery, IAntiforgeryTokenIssuer issuer)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (Xsrf.IsSafe(context.Request.Method))
        {
            if (NeedsTokens(context))
            {
                issuer.Reissue(context);
            }

            await next(context);
            return;
        }

        // Header only, and not empty: with no header value the framework would read the form (up to 51 MB of
        // multipart) and accept a form-field token. Rejected here before any body is read.
        if (StringValues.IsNullOrEmpty(context.Request.Headers[Xsrf.HeaderName]) || !await antiforgery.IsRequestValidAsync(context))
        {
            issuer.Reissue(context);
            await ApiProblem.Create(ProblemCodes.AntiforgeryFailed).ExecuteAsync(context);
            return;
        }

        await next(context);
    }

    /// <summary>Not for publicly cacheable endpoints (the branding logo): a Set-Cookie would make them no-store.</summary>
    private static bool NeedsTokens(HttpContext context)
    {
        var cookies = context.Request.Cookies;
        return (!cookies.ContainsKey(Xsrf.RequestCookieName) || !cookies.ContainsKey(Xsrf.CookieName))
            && context.GetEndpoint()?.Metadata.GetMetadata<PublicCachingMetadata>() is null;
    }
}
