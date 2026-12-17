using Microsoft.Extensions.Configuration;

namespace ServiceDesk.Identity.Infrastructure.Seeding;

/// <summary>
/// The first-admin settings are unsafe or incomplete; startup stops (D-047). The message names settings and sources
/// only, never a value. The type name itself is what the seeding runner logs, so it says what went wrong.
/// </summary>
internal sealed class FirstAdminConfigurationException(string message) : InvalidOperationException(message);

/// <summary>
/// <c>Seeding:Admin</c> (D-047, SECURITY §5): the first admin's email, display name and password. The password may
/// come only from environment variables or user-secrets (or in-memory configuration set in code), never from a
/// configuration file such as <c>appsettings*.json</c>. <see cref="ToString"/> never shows the password.
/// </summary>
internal sealed class FirstAdminSettings
{
    public const string SectionName = "Seeding:Admin";
    public const string EmailKey = SectionName + ":Email";
    public const string DisplayNameKey = SectionName + ":DisplayName";
    public const string PasswordKey = SectionName + ":Password";

    private static readonly ConfigurationOriginKind[] _allowedPasswordOrigins =
        [ConfigurationOriginKind.EnvironmentVariables, ConfigurationOriginKind.UserSecrets, ConfigurationOriginKind.InMemory];

    private FirstAdminSettings(string? email, string? displayName, string password) =>
        (Email, DisplayName, Password) = (email?.Trim(), displayName?.Trim(), password);

    public string? Email { get; }

    public string? DisplayName { get; }

    public string Password { get; }

    /// <summary>
    /// Reads <c>Seeding:Admin</c>. Returns <see langword="null"/> when no password is set (not configured). Throws
    /// <see cref="FirstAdminConfigurationException"/> if any configuration file, or another disallowed source, holds
    /// a password, even one a later source overrides.
    /// </summary>
    public static FirstAdminSettings? Read(IConfiguration configuration, string? userSecretsRoot)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var origins = ConfigurationOrigins.Find(configuration, PasswordKey, userSecretsRoot)
            ?? throw new FirstAdminConfigurationException(
                $"The source of {PasswordKey} can't be checked: the configuration is not a configuration root.");
        var disallowed = origins.Where(o => !_allowedPasswordOrigins.Contains(o.Kind)).Select(o => o.Name).Distinct().ToList();
        if (disallowed.Count > 0)
        {
            throw new FirstAdminConfigurationException(
                $"{PasswordKey} is set in {string.Join(", ", disallowed)}. It must come only from an environment variable "
                + "(Seeding__Admin__Password) or user-secrets; remove it there (SECURITY §5, D-047).");
        }

        var password = configuration[PasswordKey];
        return string.IsNullOrEmpty(password)
            ? null
            : new FirstAdminSettings(configuration[EmailKey], configuration[DisplayNameKey], password);
    }

    /// <summary>Throws unless the email and display name are set too.</summary>
    public void EnsureComplete()
    {
        var missing = new[] { (EmailKey, Email), (DisplayNameKey, DisplayName) }
            .Where(x => string.IsNullOrEmpty(x.Item2))
            .Select(x => x.Item1)
            .ToList();
        if (missing.Count > 0)
        {
            throw new FirstAdminConfigurationException($"{PasswordKey} is set, but {string.Join(" and ", missing)} is not.");
        }
    }

    public override string ToString() => nameof(FirstAdminSettings);
}
