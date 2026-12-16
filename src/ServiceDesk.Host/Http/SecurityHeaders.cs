namespace ServiceDesk.Host.Http;

/// <summary>Response security headers (SECURITY §5, N-12, D-022), set on every response including errors.</summary>
internal static class SecurityHeaders
{
    public const string ContentSecurityPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; font-src 'self'; "
        + "connect-src 'self'; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'";

    /// <summary>One year. Sent only on HTTPS responses outside Development, and never for loopback hosts.</summary>
    public const string StrictTransportSecurity = "max-age=31536000";

    public static void Apply(HttpContext context, bool sendHsts)
    {
        var headers = context.Response.Headers;
        headers.ContentSecurityPolicy = ContentSecurityPolicy;
        headers.XContentTypeOptions = "nosniff";
        headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
        headers.XFrameOptions = "DENY";

        if (sendHsts && context.Request.IsHttps && !IsLoopbackHost(context.Request.Host.Host))
        {
            headers.StrictTransportSecurity = StrictTransportSecurity;
        }
    }

    /// <summary>The same exclusions as the built-in <c>HstsOptions.ExcludedHosts</c>: a browser would pin HSTS for every local app.</summary>
    private static bool IsLoopbackHost(string host) =>
        host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || host is "127.0.0.1" or "[::1]";
}
