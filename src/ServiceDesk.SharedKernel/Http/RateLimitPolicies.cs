namespace ServiceDesk.SharedKernel.Http;

/// <summary>
/// Named per-IP rate-limit policies for the anonymous <c>/api/auth</c> endpoints (SECURITY §5, D-045).
/// Attach with <c>.RequireRateLimiting(RateLimitPolicies.AuthLogin)</c>. Limits are configured under
/// <c>RateLimiting:&lt;policy&gt;</c> (<c>PermitLimit</c>, <c>Window</c>); rejections are <c>429 rate-limited</c>.
/// </summary>
public static class RateLimitPolicies
{
    /// <summary>Login: 10 per minute per IP by default.</summary>
    public const string AuthLogin = "auth-login";

    /// <summary>Register, resend verification, forgot password: 10 per 15 minutes per IP by default.</summary>
    public const string AuthEmail = "auth-email";

    /// <summary>Verify email, reset password, invitation lookup and accept: 20 per 15 minutes per IP by default.</summary>
    public const string AuthToken = "auth-token";
}
