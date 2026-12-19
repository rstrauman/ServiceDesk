namespace ServiceDesk.Identity.Domain;

/// <summary>
/// A server-side sign-in session (<c>identity.Sessions</c>, DATABASE §2, D-052). The cookie holds only a random session
/// key; the row is found by the key's SHA-256, so reading the table never yields a usable cookie. Deleting the row ends
/// the session at once.
/// </summary>
internal sealed class UserSession
{
    public const int IdLength = 32;

    // For EF Core.
    private UserSession()
    {
        Id = [];
        Ticket = [];
    }

    private UserSession(byte[] id, Guid userId, byte[] ticket, DateTime now, DateTime expiresAt)
    {
        Id = id;
        UserId = userId;
        Ticket = ticket;
        CreatedAt = now;
        LastSeenAt = now;
        ExpiresAt = expiresAt;
    }

    /// <summary>SHA-256 of the session key.</summary>
    public byte[] Id { get; private set; }

    public Guid UserId { get; private set; }

    /// <summary>The authentication ticket, encrypted with Data Protection.</summary>
    public byte[] Ticket { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public DateTime LastSeenAt { get; private set; }

    public DateTime ExpiresAt { get; private set; }

    public static UserSession Start(byte[] id, Guid userId, byte[] protectedTicket, DateTime now, DateTime expiresAt)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(protectedTicket);
        if (id.Length != IdLength)
        {
            throw new ArgumentException($"A session ID is {IdLength} bytes.", nameof(id));
        }

        if (expiresAt <= now)
        {
            throw new ArgumentOutOfRangeException(nameof(expiresAt), "A session must expire after it starts.");
        }

        return new UserSession(id, userId, protectedTicket, now, expiresAt);
    }
}
