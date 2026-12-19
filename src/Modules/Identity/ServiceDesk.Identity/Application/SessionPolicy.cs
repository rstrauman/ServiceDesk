namespace ServiceDesk.Identity.Application;

/// <summary>The SECURITY §2.2 session policy (D-015) and the session cookie's name (SECURITY §1, D-022).</summary>
internal static class SessionPolicy
{
    /// <summary>
    /// <c>__Host-</c> (ASVS V3.3.1): browsers accept it only with <c>Secure</c>, <c>Path=/</c> and no <c>Domain</c>, so
    /// another subdomain can't set or overwrite it.
    /// </summary>
    public const string CookieName = "__Host-sd-session";

    /// <summary>
    /// Names the Data Protection key ring (D-050), so every instance and every release reads the same keys whatever
    /// its content root.
    /// </summary>
    public const string DataProtectionApplicationName = "ServiceDesk";

    /// <summary>
    /// The claim, in the stored ticket only, holding the session's ID as lower-case hex (the SHA-256 of the cookie's
    /// session key, never the key), so a request can tell which session it belongs to.
    /// </summary>
    public const string SessionIdClaimType = "servicedesk:sid";

    /// <summary>The Data Protection purpose that encrypts stored tickets (D-052).</summary>
    public const string TicketProtectorPurpose = "ServiceDesk.Identity.Sessions.v1";

    /// <summary>8-hour sliding expiration.</summary>
    public static readonly TimeSpan IdleTimeout = TimeSpan.FromHours(8);

    /// <summary>"Remember me": a persistent cookie for 14 days, also sliding.</summary>
    public static readonly TimeSpan RememberMeLifetime = TimeSpan.FromDays(14);

    /// <summary>
    /// D-053: however actively it is used, a session ends this long after sign-in (its <c>CreatedAt</c>). Renewals
    /// never move its expiry, or a persistent cookie's, past that point; the user signs in again.
    /// </summary>
    public static readonly TimeSpan AbsoluteLifetime = TimeSpan.FromDays(30);

    /// <summary>The security stamp, and the account's active state, are checked again at least this often.</summary>
    public static readonly TimeSpan RevalidationInterval = TimeSpan.FromMinutes(5);

    /// <summary>
    /// A session's <c>LastSeenAt</c> and sliding <c>ExpiresAt</c> are written at most this often from ordinary requests,
    /// so an active user costs one small UPDATE a minute, not one per request. Cookie renewals (half the lifetime, or the
    /// 5-minute revalidation) always write.
    /// </summary>
    public static readonly TimeSpan SessionWriteThrottle = TimeSpan.FromMinutes(1);
}
