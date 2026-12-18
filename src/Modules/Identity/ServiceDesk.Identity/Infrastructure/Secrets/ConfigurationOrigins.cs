using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.CommandLine;
using Microsoft.Extensions.Configuration.EnvironmentVariables;
using Microsoft.Extensions.Configuration.Memory;
using Microsoft.Extensions.Configuration.UserSecrets;

namespace ServiceDesk.Identity.Infrastructure.Secrets;

/// <summary>Where a configuration value came from.</summary>
internal enum ConfigurationOriginKind
{
    EnvironmentVariables,
    UserSecrets,

    /// <summary>Values added in code (<c>AddInMemoryCollection</c>): test hosts and programmatic setup, never a file.</summary>
    InMemory,

    /// <summary>Any other file: <c>appsettings*.json</c>, XML, INI, or a JSON file outside the user-secrets folder.</summary>
    File,
    CommandLine,
    Other,
}

/// <param name="Name">Safe to log: a file name, or the provider type. Never the value.</param>
internal sealed record ConfigurationOrigin(ConfigurationOriginKind Kind, string Name);

/// <summary>
/// Finds which configuration providers supply a key, by walking <see cref="IConfigurationRoot.Providers"/>
/// (including chained configurations). Used to keep secrets out of committed files (SECURITY §5, D-047).
/// </summary>
internal static class ConfigurationOrigins
{
    public const string UserSecretsFileName = "secrets.json";

    /// <summary>
    /// Every provider holding a non-empty value for <paramref name="key"/>, lowest precedence first; including
    /// providers whose value is overridden by a later one. Returns <see langword="null"/> if
    /// <paramref name="configuration"/> is not a root, so the providers can't be inspected.
    /// </summary>
    /// <param name="userSecretsRoot">The folder holding one sub-folder per user-secrets ID.</param>
    public static IReadOnlyList<ConfigurationOrigin>? Find(IConfiguration configuration, string key, string? userSecretsRoot)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        if (configuration is not IConfigurationRoot root)
        {
            return null;
        }

        var found = new List<ConfigurationOrigin>();
        Collect(root, key, userSecretsRoot, found);
        return found;
    }

    /// <summary>Where a secret may come from (SECURITY §5, D-047, D-049): never a file anyone could commit.</summary>
    public static readonly IReadOnlySet<ConfigurationOriginKind> SecretOrigins = new HashSet<ConfigurationOriginKind>
    {
        ConfigurationOriginKind.EnvironmentVariables,
        ConfigurationOriginKind.UserSecrets,
        ConfigurationOriginKind.InMemory,
    };

    /// <summary>
    /// The sources (names safe to log) that hold a non-empty <paramref name="key"/> but may not hold a secret: any
    /// configuration file except user-secrets, the command line, or an unknown provider. Includes sources whose
    /// value a later one overrides. Throws <paramref name="refuse"/>'s exception if the providers can't be inspected.
    /// </summary>
    public static IReadOnlyList<string> DisallowedSecretSources(IConfiguration configuration, string key, string? userSecretsRoot, Func<string, Exception> refuse)
    {
        ArgumentNullException.ThrowIfNull(refuse);
        var origins = Find(configuration, key, userSecretsRoot)
            ?? throw refuse($"The source of {key} can't be checked: the configuration is not a configuration root.");
        return [.. origins.Where(o => !SecretOrigins.Contains(o.Kind)).Select(o => o.Name).Distinct()];
    }

    /// <summary>The user-secrets folder of this machine and user (see <see cref="PathHelper"/>), or null if there is none.</summary>
    public static string? DefaultUserSecretsRoot()
    {
        try
        {
            var probe = PathHelper.GetSecretsPathFromSecretsId("servicedesk");
            return Path.GetDirectoryName(Path.GetDirectoryName(probe));
        }
        catch (InvalidOperationException)
        {
            return null; // Neither APPDATA nor HOME is set: user-secrets can't exist.
        }
    }

    private static void Collect(IConfigurationRoot root, string key, string? userSecretsRoot, List<ConfigurationOrigin> found)
    {
        foreach (var provider in root.Providers)
        {
            if (provider is ChainedConfigurationProvider { Configuration: IConfigurationRoot chained })
            {
                Collect(chained, key, userSecretsRoot, found);
                continue;
            }

            if (provider.TryGet(key, out var value) && !string.IsNullOrEmpty(value))
            {
                found.Add(Classify(provider, userSecretsRoot));
            }
        }
    }

    internal static ConfigurationOrigin Classify(IConfigurationProvider provider, string? userSecretsRoot) => provider switch
    {
        EnvironmentVariablesConfigurationProvider => new(ConfigurationOriginKind.EnvironmentVariables, "environment variables"),
        MemoryConfigurationProvider => new(ConfigurationOriginKind.InMemory, "in-memory configuration"),
        CommandLineConfigurationProvider => new(ConfigurationOriginKind.CommandLine, "command-line arguments"),
        FileConfigurationProvider file when IsUserSecrets(file.Source, userSecretsRoot) => new(ConfigurationOriginKind.UserSecrets, "user-secrets"),
        FileConfigurationProvider file => new(ConfigurationOriginKind.File, Path.GetFileName(file.Source.Path) ?? "a configuration file"),
        _ => new(ConfigurationOriginKind.Other, provider.GetType().Name),
    };

    /// <summary>True for <c>&lt;userSecretsRoot&gt;/&lt;id&gt;/secrets.json</c>, the file <c>AddUserSecrets</c> reads.</summary>
    private static bool IsUserSecrets(FileConfigurationSource source, string? userSecretsRoot)
    {
        if (string.IsNullOrEmpty(userSecretsRoot) || source.Path is null)
        {
            return false;
        }

        var physicalPath = source.FileProvider?.GetFileInfo(source.Path).PhysicalPath;
        if (physicalPath is null || !string.Equals(Path.GetFileName(physicalPath), UserSecretsFileName, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var secretsFolderParent = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(physicalPath)));
        return secretsFolderParent is not null && string.Equals(
            Path.TrimEndingDirectorySeparator(secretsFolderParent),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(userSecretsRoot)),
            OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }
}
