using System.Buffers.Text;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ServiceDesk.Identity.Application;
using ServiceDesk.Identity.Domain;

namespace ServiceDesk.Identity.Infrastructure.Sessions;

/// <summary>
/// The cookie's <see cref="ITicketStore"/> (D-052): the session cookie carries only a random key, and the ticket lives in
/// <c>identity.Sessions</c>, under the key's SHA-256 and encrypted with Data Protection.
/// <list type="bullet">
/// <item>Every sign-in stores a new row under a new random key. A sign-in never reuses the key of the session the request
/// arrived with: <see cref="PreviousSessionMiddleware"/> sets that cookie aside before authentication.</item>
/// <item>Sign-out (and a session rejected at revalidation or expired) calls <see cref="RemoveAsync(string, HttpContext, CancellationToken)"/>, which deletes the row.</item>
/// <item>A missing or expired row means no session: a replayed cookie after sign-out is a 401. An expired row read
/// by a request is deleted then.</item>
/// <item>Renewal only updates an existing row of the ticket's own user, so it never brings a deleted session back
/// and never puts one user's ticket under another user's session.</item>
/// <item><c>ExpiresAt</c> slides with use, written at most once per <see cref="SessionPolicy.SessionWriteThrottle"/>.</item>
/// <item>D-053: a session ends <see cref="SessionPolicy.AbsoluteLifetime"/> after its <c>CreatedAt</c>, however it is
/// used. No renewal moves the row's expiry, the stored ticket's, or (through <see cref="SessionLifetimeCookieManager"/>)
/// a persistent cookie's past that point.</item>
/// </list>
/// A singleton (cookie options hold it), so each call uses its own scope and DbContext.
/// </summary>
internal sealed class SessionTicketStore(IServiceScopeFactory scopes, IDataProtectionProvider dataProtection, TimeProvider time) : ITicketStore
{
    private static readonly double _absoluteLifetimeDays = SessionPolicy.AbsoluteLifetime.TotalDays;

    private readonly IDataProtector _protector = dataProtection.CreateProtector(SessionPolicy.TicketProtectorPurpose);

    /// <summary>The ID stored for a session key: its SHA-256.</summary>
    public static byte[] IdFor(string key) => SHA256.HashData(Encoding.UTF8.GetBytes(key));

    public Task<string> StoreAsync(AuthenticationTicket ticket) => StoreAsync(ticket, httpContext: null, CancellationToken.None);

    public Task<string> StoreAsync(AuthenticationTicket ticket, CancellationToken cancellationToken) =>
        StoreAsync(ticket, httpContext: null, cancellationToken);

    /// <summary>
    /// Stores the ticket as a new session under a new random key. Also adds the session ID claim to
    /// <paramref name="ticket"/>'s own principal, so the principal the caller signed in with (the request's user from
    /// then on) knows its session, as a principal read back from the store does.
    /// </summary>
    public async Task<string> StoreAsync(AuthenticationTicket ticket, HttpContext? httpContext, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        var key = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var id = IdFor(key);
        var now = time.GetUtcNow().UtcDateTime;
        var userId = UserIdOf(ticket) ?? throw new InvalidOperationException("The ticket has no user ID.");
        var limit = now.AddDays(_absoluteLifetimeDays);
        AddSessionId(ticket.Principal, id);
        SessionLifetimeCookieManager.SetLimit(httpContext, limit);

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        db.Sessions.Add(UserSession.Start(id, userId, Protect(ticket, id), now, Min(ExpiresAt(ticket, now), limit)));
        await db.SaveChangesAsync(cancellationToken);
        return key;
    }

    public Task<AuthenticationTicket?> RetrieveAsync(string key) => RetrieveAsync(key, httpContext: null, CancellationToken.None);

    public Task<AuthenticationTicket?> RetrieveAsync(string key, CancellationToken cancellationToken) =>
        RetrieveAsync(key, httpContext: null, cancellationToken);

    public async Task<AuthenticationTicket?> RetrieveAsync(string key, HttpContext? httpContext, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(key);
        var id = IdFor(key);
        var now = time.GetUtcNow().UtcDateTime;

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var row = await LoadAsync(db, id, cancellationToken);
        if (row is null)
        {
            return null;
        }

        // Expired, or (D-053) past the absolute lifetime: the session is over, and its row goes now rather than at the
        // daily cleanup.
        if (!row.IsLive(now))
        {
            await db.Sessions.Where(s => s.Id == id).ExecuteDeleteAsync(cancellationToken);
            return null;
        }

        SessionLifetimeCookieManager.SetLimit(httpContext, row.Limit);

        // Throttled slide: an active session moves its expiry forward at most once a minute, never past the absolute
        // limit. The WHERE keeps it to the existing row of the same user, so a concurrent sign-out wins.
        if (now - row.LastSeenAt >= SessionPolicy.SessionWriteThrottle)
        {
            var expiresAt = Min(Max(row.ExpiresAt, now + Lifetime(row.Ticket)), row.Limit);
            await db.Sessions
                .Where(s => s.Id == id && s.UserId == row.UserId)
                .ExecuteUpdateAsync(u => u.SetProperty(s => s.LastSeenAt, now).SetProperty(s => s.ExpiresAt, expiresAt), cancellationToken);
        }

        return row.Ticket;
    }

    /// <summary>
    /// The live session's ticket, read only: no slide, no write. Null when there is no such session, as for
    /// <see cref="RetrieveAsync(string, HttpContext, CancellationToken)"/>.
    /// </summary>
    public async Task<AuthenticationTicket?> FindAsync(string key, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(key);
        var now = time.GetUtcNow().UtcDateTime;
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        return await LoadAsync(db, IdFor(key), cancellationToken) is { } row && row.IsLive(now) ? row.Ticket : null;
    }

    public Task RenewAsync(string key, AuthenticationTicket ticket) => RenewAsync(key, ticket, httpContext: null, CancellationToken.None);

    public Task RenewAsync(string key, AuthenticationTicket ticket, CancellationToken cancellationToken) =>
        RenewAsync(key, ticket, httpContext: null, cancellationToken);

    public async Task RenewAsync(string key, AuthenticationTicket ticket, HttpContext? httpContext, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(ticket);
        var id = IdFor(key);
        var now = time.GetUtcNow().UtcDateTime;
        if (UserIdOf(ticket) is not { } userId)
        {
            return;
        }

        // D-053: the stored ticket's expiry never passes the session's absolute limit, known from the RetrieveAsync
        // earlier in the request. The row's expiry is capped in the UPDATE itself, from its own CreatedAt.
        if (SessionLifetimeCookieManager.GetLimit(httpContext) is { } limit && ticket.Properties.ExpiresUtc > limit)
        {
            ticket.Properties.ExpiresUtc = new DateTimeOffset(limit, TimeSpan.Zero);
        }

        var protectedTicket = Protect(ticket, id);
        var expiresAt = ExpiresAt(ticket, now);

        // An UPDATE only, and only of a row of the ticket's own user: renewing a session that was deleted (signed out
        // elsewhere, ended by EndAllAsync) or that belongs to someone else changes nothing.
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        await db.Sessions
            .Where(s => s.Id == id && s.UserId == userId)
            .ExecuteUpdateAsync(
                u => u
                    .SetProperty(s => s.Ticket, protectedTicket)
                    .SetProperty(s => s.LastSeenAt, now)
                    .SetProperty(s => s.ExpiresAt, s => s.CreatedAt.AddDays(_absoluteLifetimeDays) < expiresAt ? s.CreatedAt.AddDays(_absoluteLifetimeDays) : expiresAt),
                cancellationToken);
    }

    public Task RemoveAsync(string key) => RemoveAsync(key, CancellationToken.None);

    public Task RemoveAsync(string key, HttpContext httpContext, CancellationToken cancellationToken) =>
        RemoveAsync(key, cancellationToken);

    public async Task RemoveAsync(string key, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(key);
        var id = IdFor(key);
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        await db.Sessions.Where(s => s.Id == id).ExecuteDeleteAsync(cancellationToken);
    }

    /// <summary>
    /// The session's row and decrypted ticket, or null when the row is missing, the ticket can't be decrypted, or it
    /// isn't the row's user's ticket. An expired row is still returned, so the caller decides whether to delete it.
    /// </summary>
    private async Task<StoredSession?> LoadAsync(IdentityDbContext db, byte[] id, CancellationToken cancellationToken)
    {
        var row = await db.Sessions.AsNoTracking()
            .Where(s => s.Id == id)
            .Select(s => new { s.UserId, s.Ticket, s.CreatedAt, s.LastSeenAt, s.ExpiresAt })
            .SingleOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return null;
        }

        var ticket = Unprotect(row.Ticket);
        return ticket is not null && UserIdOf(ticket) == row.UserId
            ? new StoredSession(row.UserId, ticket, row.CreatedAt.AddDays(_absoluteLifetimeDays), row.LastSeenAt, row.ExpiresAt)
            : null;
    }

    private static Guid? UserIdOf(AuthenticationTicket ticket) =>
        Guid.TryParse(ticket.Principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    /// <summary>The ticket's own expiry, or the idle timeout from now.</summary>
    private static DateTime ExpiresAt(AuthenticationTicket ticket, DateTime now) =>
        ticket.Properties.ExpiresUtc?.UtcDateTime ?? now + SessionPolicy.IdleTimeout;

    /// <summary>8 hours, or 14 days with "remember me": the span the cookie handler slides by.</summary>
    private static TimeSpan Lifetime(AuthenticationTicket ticket) =>
        ticket.Properties is { IssuedUtc: { } issued, ExpiresUtc: { } expires } && expires > issued ? expires - issued : SessionPolicy.IdleTimeout;

    private static DateTime Max(DateTime a, DateTime b) => a > b ? a : b;

    private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;

    private static void AddSessionId(ClaimsPrincipal principal, byte[] id)
    {
        if (principal.Identity is ClaimsIdentity identity && !principal.HasClaim(c => c.Type == SessionPolicy.SessionIdClaimType))
        {
            identity.AddClaim(new Claim(SessionPolicy.SessionIdClaimType, Convert.ToHexStringLower(id)));
        }
    }

    /// <summary>Serializes and encrypts the ticket, with the session ID claim so the request knows its own session.</summary>
    private byte[] Protect(AuthenticationTicket ticket, byte[] id)
    {
        var principal = ticket.Principal.Clone();
        AddSessionId(principal, id);
        var stored = new AuthenticationTicket(principal, ticket.Properties, ticket.AuthenticationScheme);
        return _protector.Protect(TicketSerializer.Default.Serialize(stored));
    }

    /// <summary>Null if the bytes can't be decrypted (e.g. keys lost): no session, rather than an error.</summary>
    private AuthenticationTicket? Unprotect(byte[] protectedTicket)
    {
        try
        {
            return TicketSerializer.Default.Deserialize(_protector.Unprotect(protectedTicket));
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    /// <param name="Limit">D-053: <c>CreatedAt</c> plus the absolute lifetime (UTC).</param>
    private sealed record StoredSession(Guid UserId, AuthenticationTicket Ticket, DateTime Limit, DateTime LastSeenAt, DateTime ExpiresAt)
    {
        public bool IsLive(DateTime now) => ExpiresAt > now && Limit > now;
    }
}
