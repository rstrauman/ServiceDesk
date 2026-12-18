using Microsoft.Extensions.Configuration;
using ServiceDesk.Identity.Infrastructure.Secrets;
using ServiceDesk.Identity.Infrastructure.Seeding;

namespace ServiceDesk.Identity.Tests.Infrastructure.Seeding;

/// <summary>
/// D-047, SECURITY §5: where <c>Seeding:Admin:Password</c> may come from. Files are written to a temporary folder,
/// which also stands in for the user-secrets folder, so nothing outside it is touched.
/// </summary>
public sealed class FirstAdminSettingsTests : IDisposable
{
    private const string _password = "Pw-For-Origin-Tests-0001";

    private readonly DirectoryInfo _root = System.IO.Directory.CreateTempSubdirectory("sd-identity-settings-");

    private string UserSecretsRoot => Path.Combine(_root.FullName, "usersecrets");

    [Theory]
    [InlineData("appsettings.json")]
    [InlineData("appsettings.Development.json")]
    [InlineData("appsettings.Production.json")]
    public void D047_a_password_in_an_appsettings_file_is_refused_without_showing_it(string fileName)
    {
        var configuration = new ConfigurationBuilder().AddJsonFile(WriteSettings(Path.Combine(_root.FullName, "app"), fileName)).Build();

        var error = Assert.Throws<FirstAdminConfigurationException>(() => FirstAdminSettings.Read(configuration, UserSecretsRoot));

        Assert.Contains($"Seeding:Admin:Password is set in {fileName}", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(_password, error.ToString(), StringComparison.Ordinal);
    }

    // An environment variable overriding the file does not make the committed file safe.
    [Fact]
    public void D047_a_password_in_appsettings_is_refused_even_when_overridden()
    {
        var prefix = $"SDTEST_{Guid.NewGuid():N}_";
        Environment.SetEnvironmentVariable($"{prefix}Seeding__Admin__Password", "Another-_password-0002");
        try
        {
            var configuration = new ConfigurationBuilder()
                .AddJsonFile(WriteSettings(Path.Combine(_root.FullName, "app"), "appsettings.json"))
                .AddEnvironmentVariables(prefix)
                .Build();

            var error = Assert.Throws<FirstAdminConfigurationException>(() => FirstAdminSettings.Read(configuration, UserSecretsRoot));

            Assert.Contains("appsettings.json", error.Message, StringComparison.Ordinal);
        }
        finally
        {
            Environment.SetEnvironmentVariable($"{prefix}Seeding__Admin__Password", null);
        }
    }

    [Fact]
    public void D047_a_password_from_user_secrets_is_accepted()
    {
        var secrets = WriteSettings(Path.Combine(UserSecretsRoot, "servicedesk-test-id"), "secrets.json");
        var configuration = new ConfigurationBuilder().AddJsonFile(secrets).Build();

        var settings = FirstAdminSettings.Read(configuration, UserSecretsRoot);

        Assert.NotNull(settings);
        Assert.Equal(_password, settings.RevealPassword());
        Assert.Equal("admin@example.test", settings.Email);
        Assert.Equal("Ada Admin", settings.DisplayName);
        Assert.DoesNotContain(_password, settings.ToString(), StringComparison.Ordinal);
    }

    // A file named secrets.json anywhere else (the content root, say) is just a file.
    [Fact]
    public void D047_a_secrets_json_outside_the_user_secrets_folder_is_refused()
    {
        var configuration = new ConfigurationBuilder().AddJsonFile(WriteSettings(Path.Combine(_root.FullName, "app"), "secrets.json")).Build();

        var error = Assert.Throws<FirstAdminConfigurationException>(() => FirstAdminSettings.Read(configuration, UserSecretsRoot));

        Assert.Contains("is set in secrets.json", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void D047_a_password_from_an_environment_variable_is_accepted()
    {
        var prefix = $"SDTEST_{Guid.NewGuid():N}_";
        Environment.SetEnvironmentVariable($"{prefix}Seeding__Admin__Password", _password);
        try
        {
            var configuration = new ConfigurationBuilder().AddEnvironmentVariables(prefix).Build();

            Assert.Equal(_password, FirstAdminSettings.Read(configuration, UserSecretsRoot)?.RevealPassword());
        }
        finally
        {
            Environment.SetEnvironmentVariable($"{prefix}Seeding__Admin__Password", null);
        }
    }

    // Values set in code (test hosts, programmatic setup) are not a file anyone commits.
    [Fact]
    public void A_password_set_in_memory_is_accepted()
    {
        var configuration = Memory(new() { ["Seeding:Admin:Password"] = _password });

        Assert.Equal(_password, FirstAdminSettings.Read(configuration, UserSecretsRoot)?.RevealPassword());
    }

    [Fact]
    public void D047_a_password_on_the_command_line_is_refused()
    {
        var configuration = new ConfigurationBuilder().AddCommandLine([$"--Seeding:Admin:Password={_password}"]).Build();

        var error = Assert.Throws<FirstAdminConfigurationException>(() => FirstAdminSettings.Read(configuration, UserSecretsRoot));

        Assert.Contains("command-line arguments", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(_password, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_password_in_a_chained_configuration_file_is_found_too()
    {
        var inner = new ConfigurationBuilder().AddJsonFile(WriteSettings(Path.Combine(_root.FullName, "app"), "appsettings.json")).Build();
        var configuration = new ConfigurationBuilder().AddConfiguration(inner).Build();

        Assert.Throws<FirstAdminConfigurationException>(() => FirstAdminSettings.Read(configuration, UserSecretsRoot));
    }

    // Email and display name are not secrets: they may sit in appsettings.json.
    [Fact]
    public void D047_without_a_password_the_admin_is_not_configured()
    {
        var file = Path.Combine(_root.FullName, "app", "appsettings.json");
        System.IO.Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, """{ "Seeding": { "Admin": { "Email": "admin@example.test", "DisplayName": "Ada Admin", "Password": "" } } }""");
        var configuration = new ConfigurationBuilder().AddJsonFile(file).Build();

        Assert.Null(FirstAdminSettings.Read(configuration, UserSecretsRoot));
        Assert.Null(FirstAdminSettings.Read(new ConfigurationBuilder().Build(), UserSecretsRoot));
    }

    [Theory]
    [InlineData(null, "Ada", "Seeding:Admin:Email")]
    [InlineData("admin@example.test", " ", "Seeding:Admin:DisplayName")]
    [InlineData(null, null, "Seeding:Admin:Email and Seeding:Admin:DisplayName")]
    public void D047_a_password_without_email_or_display_name_is_incomplete(string? email, string? displayName, string missing)
    {
        var settings = FirstAdminSettings.Read(
            Memory(new() { ["Seeding:Admin:Password"] = _password, ["Seeding:Admin:Email"] = email, ["Seeding:Admin:DisplayName"] = displayName }),
            UserSecretsRoot)!;

        var error = Assert.Throws<FirstAdminConfigurationException>(settings.EnsureComplete);

        Assert.Equal($"Seeding:Admin:Password is set, but {missing} is not.", error.Message);
    }

    [Fact]
    public void The_default_user_secrets_folder_is_the_one_AddUserSecrets_reads()
    {
        var root = ConfigurationOrigins.DefaultUserSecretsRoot();
        var expected = Path.GetDirectoryName(Path.GetDirectoryName(
            Microsoft.Extensions.Configuration.UserSecrets.PathHelper.GetSecretsPathFromSecretsId("any-id")));

        Assert.NotNull(root);
        Assert.Equal(expected, root);
    }

    public void Dispose() => _root.Delete(recursive: true);

    private static IConfigurationRoot Memory(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    private static string WriteSettings(string folder, string fileName)
    {
        System.IO.Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, fileName);
        File.WriteAllText(path, $$"""{ "Seeding": { "Admin": { "Email": "admin@example.test", "DisplayName": "Ada Admin", "Password": "{{_password}}" } } }""");
        return path;
    }
}
