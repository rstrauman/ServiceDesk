using System.Buffers.Text;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

namespace ServiceDesk.Identity.Domain;

/// <summary>
/// Invitation tokens (DATABASE §2, D-017): 32 random bytes from the OS CSPRNG, sent to the invitee as base64url. Only
/// the SHA-256 of the bytes is stored; the raw token exists once, in memory, for the invitation email.
/// </summary>
internal static class InvitationToken
{
    public const int ByteLength = 32;

    /// <summary>SHA-256 output: <c>identity.Invitations.TokenHash</c> is <c>binary(32)</c>.</summary>
    public const int HashLength = 32;

    /// <summary>A new token (43 base64url characters, no padding) and its hash.</summary>
    public static (string Token, byte[] Hash) Generate()
    {
        var bytes = RandomNumberGenerator.GetBytes(ByteLength);
        try
        {
            return (Base64Url.EncodeToString(bytes), SHA256.HashData(bytes));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    /// <summary>The length of an encoded token: 32 bytes in unpadded base64url.</summary>
    public static readonly int TokenLength = Base64Url.GetEncodedLength(ByteLength);

    /// <summary>The hash to look a presented token up by. False if it isn't a well-formed token.</summary>
    public static bool TryHash(string? token, [NotNullWhen(true)] out byte[]? hash)
    {
        hash = null;
        // TryDecodeFromChars throws on characters outside the alphabet; IsValid doesn't.
        if (token is null || token.Length != TokenLength || !Base64Url.IsValid(token, out var length) || length != ByteLength)
        {
            return false;
        }

        Span<byte> bytes = stackalloc byte[ByteLength + 1];
        try
        {
            if (!Base64Url.TryDecodeFromChars(token, bytes, out var written) || written != ByteLength)
            {
                return false;
            }

            hash = SHA256.HashData(bytes[..ByteLength]);
            return true;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }
}
