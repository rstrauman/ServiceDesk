using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using ServiceDesk.Identity.Domain;
using ServiceDesk.Identity.Infrastructure.Secrets;

namespace ServiceDesk.Identity.Tests.Infrastructure.Secrets;

/// <summary>D-049: <c>Identity:AuditEmailHashKey</c>, its sources, and the Development stand-in.</summary>
public sealed class AuditEmailHashKeySettingsTests : IDisposable
{
    private static readonly string _validKey = Convert.ToBase64String(Enumerable.Range(0, 32).Select(i => (byte)(i * 7)).ToArray());

    private readonly DirectoryInfo _root = System.IO.Directory.CreateTempSubdirectory("sd-identity-key-");

    private string UserSecretsRoot => Path.Combine(_root.FullName, "usersecrets");

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void D049_a_missing_key_refuses_outside_Development(string environment)
    {
        var error = Assert.Throws<IdentityConfigurationException>(() => Resolve(Memory([]), environment));

        Assert.StartsWith($"Identity:AuditEmailHashKey is not set (environment: {environment}).", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void D049_Development_falls_back_to_the_fixed_key() =>
        Assert.Same(AuditEmailHashKeySettings.DevelopmentKey, Resolve(Memory([]), Environments.Development));

    [Theory]
    [InlineData("Production")]
    [InlineData("Development")]
    public void D049_a_key_in_appsettings_refuses_without_showing_it(string environment)
    {
        var folder = System.IO.Directory.CreateDirectory(Path.Combine(_root.FullName, "app")).FullName;
        var file = Path.Combine(folder, "appsettings.json");
        File.WriteAllText(file, $$"""{ "Identity": { "AuditEmailHashKey": "{{_validKey}}" } }""");
        var configuration = new ConfigurationBuilder().AddJsonFile(file).Build();

        var error = Assert.Throws<IdentityConfigurationException>(() => Resolve(configuration, environment));

        Assert.Contains("Identity:AuditEmailHashKey is set in appsettings.json", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(_validKey, error.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("not base64!")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA==")] // 31 bytes
    public void D049_a_key_that_is_not_base64_of_32_bytes_refuses_in_every_environment(string value)
    {
        foreach (var environment in new[] { "Development", "Production" })
        {
            var error = Assert.Throws<IdentityConfigurationException>(() => Resolve(Memory(new() { ["Identity:AuditEmailHashKey"] = value }), environment));
            Assert.Equal("Identity:AuditEmailHashKey must be base64 of at least 32 bytes (D-049).", error.Message);
        }
    }

    [Fact]
    public void D049_a_key_from_an_environment_variable_is_used()
    {
        var prefix = $"SDTEST_{Guid.NewGuid():N}_";
        Environment.SetEnvironmentVariable($"{prefix}Identity__AuditEmailHashKey", _validKey);
        try
        {
            var key = Resolve(new ConfigurationBuilder().AddEnvironmentVariables(prefix).Build(), "Production");

            Assert.Equal(new AuditEmailHashKey(Convert.FromBase64String(_validKey)).Hash("X"), key.Hash("X"));
            Assert.NotEqual(AuditEmailHashKeySettings.DevelopmentKey.Hash("X"), key.Hash("X"));
        }
        finally
        {
            Environment.SetEnvironmentVariable($"{prefix}Identity__AuditEmailHashKey", null);
        }
    }

    [Fact]
    public void D049_a_key_from_user_secrets_is_used()
    {
        var folder = System.IO.Directory.CreateDirectory(Path.Combine(UserSecretsRoot, "servicedesk-id")).FullName;
        var file = Path.Combine(folder, "secrets.json");
        File.WriteAllText(file, $$"""{ "Identity": { "AuditEmailHashKey": "{{_validKey}}" } }""");

        var key = Resolve(new ConfigurationBuilder().AddJsonFile(file).Build(), "Staging");

        Assert.Equal(new AuditEmailHashKey(Convert.FromBase64String(_validKey)).Hash("X"), key.Hash("X"));
    }

    public void Dispose() => _root.Delete(recursive: true);

    private AuditEmailHashKey Resolve(IConfiguration configuration, string environment) =>
        AuditEmailHashKeySettings.Resolve(configuration, new HostingEnvironment { EnvironmentName = environment }, UserSecretsRoot);

    private static IConfigurationRoot Memory(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();
}
