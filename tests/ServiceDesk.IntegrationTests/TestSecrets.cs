using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;

namespace ServiceDesk.IntegrationTests;

/// <summary>Secrets that test hosts outside Development need, set as in-memory configuration (never a file).</summary>
internal static class TestSecrets
{
    public const string AuditEmailHashKeySetting = "Identity:AuditEmailHashKey";

    /// <summary>A fixed, test-only key: base64 of 32 bytes (D-049).</summary>
    public const string AuditEmailHashKey = "dGVzdC1vbmx5LWF1ZGl0LWVtYWlsLWhhc2gta2V5LTMyYg==";

    public const string PublicBaseUrlSetting = "App:PublicBaseUrl";

    /// <summary>The https URL Production test hosts send links to (required outside Development, B-014). Not a secret.</summary>
    public const string PublicBaseUrl = "https://servicedesk.test";

    /// <summary>Adds the secrets, and the other settings without a default, that Program requires outside Development.</summary>
    public static IWebHostBuilder UseTestSecrets(this IWebHostBuilder builder) =>
        builder.ConfigureAppConfiguration(c => c.AddInMemoryCollection(new Dictionary<string, string?>
        {
            [AuditEmailHashKeySetting] = AuditEmailHashKey,
            [PublicBaseUrlSetting] = PublicBaseUrl,
        }));
}
