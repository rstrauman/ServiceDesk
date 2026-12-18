using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using ServiceDesk.IntegrationTests.Http;
using ServiceDesk.IntegrationTests.Seeding;

namespace ServiceDesk.IntegrationTests.Identity;

/// <summary>
/// B-011 AC 6, 7 (D-047, SECURITY §5): the Identity seeders run by the real Program at startup, against a migrated
/// test database. Settings come from in-memory configuration, as environment variables would; the refusal tests add
/// a real <c>appsettings.*.json</c> file.
/// </summary>
[Collection(IdentityCollectionDefinition.Name)]
public sealed class IdentitySeedingTests(IdentityDatabase database) : IAsyncLifetime
{
    private const string _password = "Seeded-Admin-Pw-7c41";
    private const string _seederCategory = "ServiceDesk.Identity.Infrastructure.Seeding.FirstAdminSeeder";

    private static readonly Dictionary<string, string?> _admin = new()
    {
        ["Seeding:Admin:Email"] = "Admin@Example.test",
        ["Seeding:Admin:DisplayName"] = "Ada Admin",
        ["Seeding:Admin:Password"] = _password,
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await database.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task B011_roles_are_seeded_once()
    {
        for (var run = 1; run <= 2; run++)
        {
            await using var factory = Factory();
            using var client = factory.CreateClient();

            Assert.Equal(["ADMIN", "AGENT", "TEAMLEAD"], await database.ColumnAsync("SELECT NormalizedName FROM [identity].Roles ORDER BY NormalizedName"));
            Assert.Equal(["Admin", "Agent", "TeamLead"], await database.ColumnAsync("SELECT Name FROM [identity].Roles ORDER BY Name"));
        }
    }

    [Fact]
    public async Task D047_the_first_admin_is_created_once_as_confirmed_staff_with_the_Admin_role()
    {
        for (var run = 1; run <= 2; run++)
        {
            await using var factory = Factory(_admin);
            using var client = factory.CreateClient();

            using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative), Ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            AssertNoSecretIn(factory.Logs);
            if (run == 2)
            {
                Assert.Contains(SeederLogs(factory), e => e.Level == LogLevel.Information && e.Message.Contains("Seeding:Admin is ignored", StringComparison.Ordinal));
            }
        }

        var admin = Assert.Single(await database.ColumnAsync("""
            SELECT CONCAT_WS('|', Email, NormalizedEmail, UserName, DisplayName, Kind, ISNULL(CAST(OrganizationId AS varchar), 'null'),
                EmailConfirmed, IsActive, LockoutEnabled, AccessFailedCount)
            FROM [identity].Users
            """));
        Assert.Equal("Admin@Example.test|ADMIN@EXAMPLE.TEST|Admin@Example.test|Ada Admin|Staff|null|1|1|1|0", admin);
        Assert.Equal(["Admin"], await database.ColumnAsync("SELECT r.Name FROM [identity].UserRoles ur JOIN [identity].Roles r ON r.Id = ur.RoleId"));

        var hash = await database.ScalarAsync<string>("SELECT PasswordHash FROM [identity].Users");
        Assert.DoesNotContain(_password, hash, StringComparison.Ordinal);
        Assert.NotEqual(PasswordVerificationResult.Failed, new PasswordHasher<object>().VerifyHashedPassword(new object(), hash, _password));
    }

    [Fact]
    public async Task D047_no_admin_is_seeded_when_an_admin_exists()
    {
        await using (var rolesOnly = Factory())
        {
            using var client = rolesOnly.CreateClient();
        }

        var existing = await database.InsertUserAsync("boss@example.test", displayName: "Existing Boss");
        await database.AddToRoleAsync(existing, "Admin");

        await using var factory = Factory(_admin);
        using var _ = factory.CreateClient();

        Assert.Equal(["boss@example.test"], await database.ColumnAsync("SELECT Email FROM [identity].Users"));
        AssertNoSecretIn(factory.Logs);
    }

    [Fact]
    public async Task D047_without_a_configured_password_a_warning_is_logged_and_the_app_starts()
    {
        await using var factory = Factory(new() { ["Seeding:Admin:Email"] = "admin@example.test", ["Seeding:Admin:DisplayName"] = "Ada" });
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative), Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(0, await database.ScalarAsync<int>("SELECT COUNT(*) FROM [identity].Users"));
        var warning = Assert.Single(SeederLogs(factory), e => e.Level == LogLevel.Warning);
        Assert.Contains("Seeding:Admin:Password is not set, so no admin was created", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task D047_an_existing_non_admin_with_the_email_is_left_unchanged()
    {
        var agent = await database.InsertUserAsync("admin@example.test", displayName: "Agent Already", passwordHash: "existing-hash");

        await using var factory = Factory(_admin);
        using var client = factory.CreateClient();

        Assert.Equal(
            ["Agent Already|existing-hash|1"],
            await database.ColumnAsync("SELECT CONCAT_WS('|', DisplayName, PasswordHash, (SELECT COUNT(*) FROM [identity].Users)) FROM [identity].Users"));
        Assert.Equal(0, await database.ScalarAsync<int>("SELECT COUNT(*) FROM [identity].UserRoles"));
        var warning = Assert.Single(SeederLogs(factory), e => e.Level == LogLevel.Warning);
        Assert.Contains($"belongs to existing user {agent}, who is not an Admin", warning.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("admin@example.test", warning.Message, StringComparison.OrdinalIgnoreCase);
        AssertNoSecretIn(factory.Logs);
    }

    // Checked right after Build() (ValidateIdentityModule), so the reason surfaces from Program and nothing is seeded.
    [Theory]
    [InlineData("true")]
    [InlineData("false")] // Security review finding 2: turning seeding off doesn't skip the check.
    public async Task D047_a_password_in_appsettings_stops_startup_without_revealing_it(string seedingEnabled)
    {
        var folder = System.IO.Directory.CreateTempSubdirectory("sd-identity-appsettings-");
        try
        {
            var file = Path.Combine(folder.FullName, "appsettings.Production.json");
            await File.WriteAllTextAsync(file, $$"""{ "Seeding": { "Admin": { "Password": "{{_password}}" } } }""", Ct);
            await using var factory = Factory(new(_admin) { ["Seeding:Enabled"] = seedingEnabled });
            await using var withFile = factory.WithWebHostBuilder(b => b.ConfigureAppConfiguration(c => c.AddJsonFile(file)));

            var error = Assert.ThrowsAny<Exception>(() => withFile.CreateClient());

            Assert.Contains(Flatten(error), e => e.GetType().Name == "FirstAdminConfigurationException"
                && e.Message.StartsWith("Seeding:Admin:Password is set in appsettings.Production.json.", StringComparison.Ordinal));
            Assert.Empty(SeederLogs(factory));
            Assert.Equal(0, await database.ScalarAsync<int>("SELECT COUNT(*) FROM [identity].Roles"));
            AssertNoSecretIn(factory.Logs, error, expectLogs: false);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    // D-049: the user name is the email, so emails with RFC 5322 specials get an account.
    [Theory]
    [InlineData("o'brien@example.com")]
    [InlineData("a&b@example.com")]
    public async Task D049_an_admin_whose_email_has_specials_is_created(string email)
    {
        await using var factory = Factory(new(_admin) { ["Seeding:Admin:Email"] = email });
        using var client = factory.CreateClient();

        Assert.Equal([email], await database.ColumnAsync("SELECT UserName FROM [identity].Users"));
        Assert.Equal(1, await database.ScalarAsync<int>("SELECT COUNT(*) FROM [identity].UserRoles"));
    }

    [Theory]
    [InlineData(11, "PasswordTooShort")]
    [InlineData(129, "PasswordTooLong")]
    public async Task D047_a_password_outside_12_to_128_characters_stops_startup(int length, string code)
    {
        var weak = new string('w', length);
        await using var factory = Factory(new(_admin) { ["Seeding:Admin:Password"] = weak });

        var error = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains(Flatten(error), e => e.Message.Contains("FirstAdminConfigurationException", StringComparison.Ordinal));
        var refused = Assert.Single(SeederLogs(factory), e => e.Level == LogLevel.Critical);
        Assert.Contains($"does not meet the password policy (12–128 characters): {code}", refused.Message, StringComparison.Ordinal);
        Assert.Equal(0, await database.ScalarAsync<int>("SELECT COUNT(*) FROM [identity].Users"));
        AssertNoSecretIn(factory.Logs, error, weak);
    }

    [Theory]
    [InlineData(12)]
    [InlineData(128)]
    public async Task D047_a_password_of_12_or_128_characters_is_accepted(int length)
    {
        await using var factory = Factory(new(_admin) { ["Seeding:Admin:Password"] = new string('p', length) });
        using var client = factory.CreateClient();

        Assert.Equal(1, await database.ScalarAsync<int>("SELECT COUNT(*) FROM [identity].UserRoles"));
    }

    [Fact]
    public async Task D047_a_password_without_an_email_stops_startup()
    {
        await using var factory = Factory(new() { ["Seeding:Admin:Password"] = _password, ["Seeding:Admin:DisplayName"] = "Ada" });

        var error = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        var refused = Assert.Single(SeederLogs(factory), e => e.Level == LogLevel.Critical);
        Assert.Contains("Seeding:Admin:Password is set, but Seeding:Admin:Email is not.", refused.Message, StringComparison.Ordinal);
        AssertNoSecretIn(factory.Logs, error);
    }

    /// <summary>The real Program on the test database, with the Identity seeders (and only the modules' seeders).</summary>
    /// Seeding:Admin starts blank, so a developer's own user-secrets can't change what a test sees.
    private SeedingHostFactory Factory(Dictionary<string, string?>? settings = null)
    {
        var values = new Dictionary<string, string?>
        {
            ["Seeding:Admin:Email"] = string.Empty,
            ["Seeding:Admin:DisplayName"] = string.Empty,
            ["Seeding:Admin:Password"] = string.Empty,
        };
        foreach (var (key, value) in settings ?? [])
        {
            values[key] = value;
        }

        return new(database.ConnectionString, _ => { }, values, keepModuleSeeders: true);
    }

    private static IEnumerable<LogEntry> SeederLogs(SeedingHostFactory factory) =>
        factory.Logs.Entries.Where(e => e.Category == _seederCategory);

    /// <param name="expectLogs">False when startup stops before anything logs (the check right after Build()).</param>
    private static void AssertNoSecretIn(CapturingLoggerProvider logs, Exception? error = null, string secret = _password, bool expectLogs = true)
    {
        if (expectLogs)
        {
            Assert.NotEmpty(logs.Entries);
        }

        Assert.All(logs.Entries, e =>
        {
            Assert.DoesNotContain(secret, e.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(secret, e.Exception?.ToString() ?? string.Empty, StringComparison.Ordinal);
        });
        if (error is not null)
        {
            Assert.All(Flatten(error), e => Assert.DoesNotContain(secret, e.ToString(), StringComparison.Ordinal));
        }
    }

    private static IEnumerable<Exception> Flatten(Exception error)
    {
        for (var e = error; e is not null; e = e.InnerException)
        {
            yield return e;
            if (e is AggregateException aggregate)
            {
                foreach (var inner in aggregate.InnerExceptions.SelectMany(Flatten))
                {
                    yield return inner;
                }
            }
        }
    }
}
