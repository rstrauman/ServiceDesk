using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using ServiceDesk.Identity.Domain;

namespace ServiceDesk.Identity.Infrastructure.Secrets;

/// <summary>Identity settings are unsafe or missing; startup stops. Messages name settings and sources only, never values.</summary>
internal sealed class IdentityConfigurationException(string message) : InvalidOperationException(message);

/// <summary>
/// <c>Identity:AuditEmailHashKey</c> (D-049): base64 of at least 32 random bytes, from environment variables or
/// user-secrets only. Outside Development it is required. In Development a fixed, public key stands in when none is
/// set, so local runs and tests need no setup; a key that <i>is</i> set is checked in every environment.
/// </summary>
internal static class AuditEmailHashKeySettings
{
    public const string Key = "Identity:AuditEmailHashKey";

    /// <summary>Not a secret: the stand-in for Development only.</summary>
    internal static readonly AuditEmailHashKey DevelopmentKey =
        new(SHA256.HashData("ServiceDesk Development audit email hash key - not secret"u8));

    public static AuditEmailHashKey Resolve(IConfiguration configuration, IHostEnvironment environment, string? userSecretsRoot)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);

        var disallowed = ConfigurationOrigins.DisallowedSecretSources(
            configuration, Key, userSecretsRoot, message => new IdentityConfigurationException(message));
        if (disallowed.Count > 0)
        {
            throw new IdentityConfigurationException(
                $"{Key} is set in {string.Join(", ", disallowed)}. It must come only from an environment variable "
                + "(Identity__AuditEmailHashKey) or user-secrets; remove it there (D-049).");
        }

        var value = configuration[Key];
        if (string.IsNullOrEmpty(value))
        {
            return environment.IsDevelopment()
                ? DevelopmentKey
                : throw new IdentityConfigurationException(
                    $"{Key} is not set (environment: {environment.EnvironmentName}). Set it to base64 of at least "
                    + $"{AuditEmailHashKey.MinimumLength} random bytes, in an environment variable or user-secrets (D-049).");
        }

        var buffer = new byte[value.Length];
        try
        {
            return Convert.TryFromBase64String(value, buffer, out var length) && length >= AuditEmailHashKey.MinimumLength
                ? new AuditEmailHashKey(buffer.AsSpan(0, length))
                : throw new IdentityConfigurationException(
                    $"{Key} must be base64 of at least {AuditEmailHashKey.MinimumLength} bytes (D-049).");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(buffer);
        }
    }
}
