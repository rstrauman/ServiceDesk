using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ServiceDesk.SharedKernel.Ids;

namespace ServiceDesk.Identity.Domain;

/// <summary>The audited authentication events (SECURITY §3, DATABASE §2). Stored as names, with a CHECK listing them.</summary>
internal enum AuthAuditEventType
{
    LoginSucceeded,
    LoginFailed,
    LockedOut,
    Logout,
    PasswordResetRequested,
    PasswordResetCompleted,
    InvitationSent,
    InvitationAccepted,
    RoleChanged,
    UserDeactivated,
    UserReactivated,
}

/// <summary>
/// The typed <c>Details</c> of an audit entry, stored as JSON. Only these shapes exist, and none takes free text, so
/// a password or token can't be passed in by mistake (DATABASE §2: never passwords or tokens).
/// </summary>
internal abstract record AuthAuditDetails;

/// <summary>
/// A failed login for an email that has no account: only a keyed hash of the email is kept (DATABASE §2, D-049), so
/// someone typing a password into the email field leaves nothing readable, and a leaked log can't be matched against
/// a list of emails without the server key.
/// </summary>
internal sealed record UnknownEmailDetails : AuthAuditDetails
{
    private UnknownEmailDetails(string emailHmac) => EmailHmac = emailHmac;

    /// <summary>Lower-case hex HMAC-SHA256 of the trimmed, upper-cased (invariant) email.</summary>
    public string EmailHmac { get; }

    public static UnknownEmailDetails For(string attemptedEmail, AuditEmailHashKey key)
    {
        ArgumentNullException.ThrowIfNull(attemptedEmail);
        ArgumentNullException.ThrowIfNull(key);
        return new UnknownEmailDetails(key.Hash(attemptedEmail.Trim().ToUpperInvariant()));
    }
}

/// <summary>
/// The server key for <see cref="UnknownEmailDetails"/> (D-049): at least 32 bytes, kept outside the database. It
/// never appears in <see cref="ToString"/>.
/// </summary>
internal sealed class AuditEmailHashKey
{
    public const int MinimumLength = 32;

    private readonly byte[] _key;

    public AuditEmailHashKey(ReadOnlySpan<byte> key)
    {
        if (key.Length < MinimumLength)
        {
            throw new ArgumentException($"The key must be at least {MinimumLength} bytes.", nameof(key));
        }

        _key = key.ToArray();
    }

    /// <summary>Lower-case hex HMAC-SHA256 of <paramref name="value"/> (UTF-8).</summary>
    public string Hash(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return Convert.ToHexStringLower(HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(value)));
    }

    public override string ToString() => nameof(AuditEmailHashKey);
}

/// <summary>A user's staff roles before and after a change.</summary>
internal sealed record RoleChangeDetails(IReadOnlyList<StaffRole> OldRoles, IReadOnlyList<StaffRole> NewRoles) : AuthAuditDetails;

/// <summary>The invitation an event is about.</summary>
internal sealed record InvitationDetails(int InvitationId) : AuthAuditDetails;

/// <summary>One row of <c>identity.AuthAuditLog</c> (SECURITY §3). Append-only; kept at least a year (N-9).</summary>
internal sealed class AuthAuditEntry
{
    public const int EventTypeMaxLength = 40;
    public const int IpAddressMaxLength = 45;

    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    // For EF Core.
    private AuthAuditEntry()
    {
    }

    private AuthAuditEntry(AuthAuditEventType eventType, UserId? actor, UserId? target, IPAddress? ipAddress, AuthAuditDetails? details, DateTime occurredAt)
    {
        EventType = eventType;
        ActorUserId = actor?.Value;
        TargetUserId = target?.Value;
        IpAddress = Format(ipAddress);
        Details = details is null ? null : JsonSerializer.Serialize(details, details.GetType(), _json);
        OccurredAt = occurredAt;
    }

    public long Id { get; private set; }

    public AuthAuditEventType EventType { get; private set; }

    public Guid? ActorUserId { get; private set; }

    /// <summary>Null for a failed login with an unknown email.</summary>
    public Guid? TargetUserId { get; private set; }

    public DateTime OccurredAt { get; private set; }

    public string? IpAddress { get; private set; }

    /// <summary>JSON of an <see cref="AuthAuditDetails"/>, or null.</summary>
    public string? Details { get; private set; }

    public static AuthAuditEntry Create(
        AuthAuditEventType eventType,
        UserId? actor,
        UserId? target,
        IPAddress? ipAddress,
        AuthAuditDetails? details,
        TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        if (!Enum.IsDefined(eventType))
        {
            throw new ArgumentOutOfRangeException(nameof(eventType), eventType, "Unknown audit event type.");
        }

        return new AuthAuditEntry(eventType, actor, target, ipAddress, details, time.GetUtcNow().UtcDateTime);
    }

    /// <summary>
    /// The address as text: IPv4-mapped IPv6 as plain IPv4, and without an IPv6 zone ID, so it always fits
    /// <c>varchar(45)</c>.
    /// </summary>
    internal static string? Format(IPAddress? address)
    {
        if (address is null)
        {
            return null;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }
        else if (address.AddressFamily == AddressFamily.InterNetworkV6 && address.ScopeId != 0)
        {
            address = new IPAddress(address.GetAddressBytes());
        }

        return address.ToString();
    }
}
