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
/// <item>Sign-out (and a session rejected at revalidation or expired) calls <see cref="RemoveAsync(string, HttpContext, CancellationToken)"/>, which deletes the row.</item>
/// <item>A missing or expired row means no session: a replayed cookie after sign-out is a 401.</item>
/// <item>Renewal only updates an existing row, so it never brings a deleted session back.</item>
/// <item><c>ExpiresAt</c> slides with use, written at most once per <see cref="SessionPolicy.SessionWriteThrottle"/>.</item>
/// </list>
/// A singleton (cookie options hold it), so each call uses its own scope and DbContext.
/// </summary>
internal sealed class SessionTicketStore(IServiceScopeFactory scopes, IDataProtectionProvider dataProtection, TimeProvider time) : ITicketStore
{
    private readonly IDataProtector _protector = dataProtection.CreateProtector(SessionPolicy.TicketProtectorPurpose);

    /// <summary>The ID stored for a session key: its SHA-256.</summary>
    public static byte[] IdFor(string key) => SHA256.HashData(Encoding.UTF8.GetBytes(key));

    public Task<string> StoreAsync(AuthenticationTicket ticket) => StoreAsync(ticket, CancellationToken.None);

    public Task<string> StoreAsync(AuthenticationTicket ticket, HttpContext httpContext, CancellationToken cancellationToken) =>
        StoreAsync(ticket, cancellationToken);

    public async Task<string> StoreAsync(AuthenticationTicket ticket, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        var key = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var id = IdFor(key);
        var now = time.GetUtcNow().UtcDateTime;
        var userId = Guid.Parse(ticket.Principal.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? throw new InvalidOperationException("The ticket has no user ID."));

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        db.Sessions.Add(UserSession.Start(id, userId, Protect(ticket, id), now, ExpiresAt(ticket, now)));
        await db.SaveChangesAsync(cancellationToken);
        return key;
    }

    public Task<AuthenticationTicket?> RetrieveAsync(string key) => RetrieveAsync(key, CancellationToken.None);

    public Task<AuthenticationTicket?> RetrieveAsync(string key, HttpContext httpContext, CancellationToken cancellationToken) =>
        RetrieveAsync(key, cancellationToken);

    public async Task<AuthenticationTicket?> RetrieveAsync(string key, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(key);
        var id = IdFor(key);
        var now = time.GetUtcNow().UtcDateTime;

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var row = await db.Sessions.AsNoTracking()
            .Where(s => s.Id == id)
            .Select(s => new { s.Ticket, s.LastSeenAt, s.ExpiresAt })
            .SingleOrDefaultAsync(cancellationToken);
        if (row is null || row.ExpiresAt <= now)
        {
            return null;
        }

        var ticket = Unprotect(row.Ticket);
        if (ticket is null)
        {
            return null;
        }

        // Throttled slide: an active session moves its expiry forward at most once a minute. The WHERE keeps it to an
        // existing row, so a concurrent sign-out wins.
        if (now - row.LastSeenAt >= SessionPolicy.SessionWriteThrottle)
        {
            var expiresAt = Max(row.ExpiresAt, now + Lifetime(ticket));
            await db.Sessions
                .Where(s => s.Id == id)
                .ExecuteUpdateAsync(u => u.SetProperty(s => s.LastSeenAt, now).SetProperty(s => s.ExpiresAt, expiresAt), cancellationToken);
        }

        return ticket;
    }

    public Task RenewAsync(string key, AuthenticationTicket ticket) => RenewAsync(key, ticket, CancellationToken.None);

    public Task RenewAsync(string key, AuthenticationTicket ticket, HttpContext httpContext, CancellationToken cancellationToken) =>
        RenewAsync(key, ticket, cancellationToken);

    public async Task RenewAsync(string key, AuthenticationTicket ticket, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(ticket);
        var id = IdFor(key);
        var now = time.GetUtcNow().UtcDateTime;
        var protectedTicket = Protect(ticket, id);
        var expiresAt = ExpiresAt(ticket, now);

        // An UPDATE only: renewing a session that was deleted (signed out elsewhere, ended by EndAllAsync) changes nothing.
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        await db.Sessions
            .Where(s => s.Id == id)
            .ExecuteUpdateAsync(
                u => u.SetProperty(s => s.Ticket, protectedTicket).SetProperty(s => s.LastSeenAt, now).SetProperty(s => s.ExpiresAt, expiresAt),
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

    /// <summary>The ticket's own expiry, or the idle timeout from now.</summary>
    private static DateTime ExpiresAt(AuthenticationTicket ticket, DateTime now) =>
        ticket.Properties.ExpiresUtc?.UtcDateTime ?? now + SessionPolicy.IdleTimeout;

    /// <summary>8 hours, or 14 days with "remember me": the span the cookie handler slides by.</summary>
    private static TimeSpan Lifetime(AuthenticationTicket ticket) =>
        ticket.Properties is { IssuedUtc: { } issued, ExpiresUtc: { } expires } && expires > issued ? expires - issued : SessionPolicy.IdleTimeout;

    private static DateTime Max(DateTime a, DateTime b) => a > b ? a : b;

    /// <summary>Serializes and encrypts the ticket, with the session ID claim so the request knows its own session.</summary>
    private byte[] Protect(AuthenticationTicket ticket, byte[] id)
    {
        var sessionId = Convert.ToHexStringLower(id);
        var principal = ticket.Principal.Clone();
        if (principal.Identity is ClaimsIdentity identity && !principal.HasClaim(c => c.Type == SessionPolicy.SessionIdClaimType))
        {
            identity.AddClaim(new Claim(SessionPolicy.SessionIdClaimType, sessionId));
        }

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
}
