using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using ServiceDesk.Identity.Application;
using ServiceDesk.Identity.Domain;

namespace ServiceDesk.Identity.Infrastructure;

/// <summary>
/// The email-confirmation token provider (B-014, D-054): Identity's <see cref="UserManager{TUser}"/> uses it for
/// <c>GenerateEmailConfirmationTokenAsync</c> and email-confirmation token checks, and for nothing else. It is a
/// provider of its own, registered as <see cref="CredentialPolicy.EmailConfirmationTokenProvider"/>, so its 24-hour
/// lifespan never applies to another token: B-015 registers a separate 1-hour provider for password reset.
/// <para>
/// The token is built as Identity's <see cref="DataProtectorTokenProvider{TUser}"/> builds one (creation time, user
/// ID, purpose and security stamp, encrypted and authenticated with Data Protection under a purpose of its own), with
/// two differences: the clock is the app's <see cref="TimeProvider"/> (Identity's provider reads the system clock, so
/// expiry could not be tested), and the token is base64url, so it goes into a link as it is.
/// </para>
/// A token is valid only for the user and purpose it was made for, until <see cref="CredentialPolicy.EmailVerificationTokenLifetime"/>
/// after it was made, and while the user's security stamp is unchanged. Any malformed, tampered or foreign token is
/// simply invalid; the provider never logs a token.
/// </summary>
internal sealed class EmailConfirmationTokenProvider(IDataProtectionProvider dataProtection, TimeProvider time) : IUserTwoFactorTokenProvider<User>
{
    /// <summary>Longer input can't be a token of ours; it is rejected before any decoding.</summary>
    public const int MaxTokenLength = 1024;

    private const byte _formatVersion = 1;

    private readonly IDataProtector _protector = dataProtection.CreateProtector("ServiceDesk.Identity.EmailConfirmationToken.v1");

    public Task<bool> CanGenerateTwoFactorTokenAsync(UserManager<User> manager, User user) => Task.FromResult(false);

    public async Task<string> GenerateAsync(string purpose, UserManager<User> manager, User user)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(user);

        using var buffer = new MemoryStream();
        using (var writer = new BinaryWriter(buffer, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(_formatVersion);
            writer.Write(time.GetUtcNow().UtcTicks);
            writer.Write(await manager.GetUserIdAsync(user));
            writer.Write(purpose ?? string.Empty);
            writer.Write(await manager.GetSecurityStampAsync(user) ?? string.Empty);
        }

        return Base64Url.EncodeToString(_protector.Protect(buffer.ToArray()));
    }

    public async Task<bool> ValidateAsync(string purpose, string token, UserManager<User> manager, User user)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(user);
        if (string.IsNullOrEmpty(token) || token.Length > MaxTokenLength || !Base64Url.IsValid(token))
        {
            return false;
        }

        Payload payload;
        try
        {
            payload = Payload.Read(_protector.Unprotect(Base64Url.DecodeFromChars(token)));
        }
        catch (Exception e) when (e is CryptographicException or FormatException or EndOfStreamException or IOException)
        {
            return false;
        }

        var now = time.GetUtcNow();
        return payload.Version == _formatVersion
            && now < payload.CreatedAt + CredentialPolicy.EmailVerificationTokenLifetime
            && string.Equals(payload.UserId, await manager.GetUserIdAsync(user), StringComparison.Ordinal)
            && string.Equals(payload.Purpose, purpose, StringComparison.Ordinal)
            && string.Equals(payload.SecurityStamp, await manager.GetSecurityStampAsync(user) ?? string.Empty, StringComparison.Ordinal);
    }

    private sealed record Payload(byte Version, DateTimeOffset CreatedAt, string UserId, string Purpose, string SecurityStamp)
    {
        public static Payload Read(byte[] data)
        {
            using var reader = new BinaryReader(new MemoryStream(data), Encoding.UTF8);
            var version = reader.ReadByte();
            var ticks = reader.ReadInt64();
            if (ticks < DateTimeOffset.MinValue.UtcTicks || ticks > DateTimeOffset.MaxValue.UtcTicks)
            {
                throw new FormatException("The token's creation time is out of range.");
            }

            var payload = new Payload(version, new DateTimeOffset(ticks, TimeSpan.Zero), reader.ReadString(), reader.ReadString(), reader.ReadString());
            return reader.BaseStream.Position == reader.BaseStream.Length
                ? payload
                : throw new FormatException("The token has trailing data.");
        }
    }
}
