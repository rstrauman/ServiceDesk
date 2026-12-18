using System.Text.Json;
using Microsoft.Extensions.Configuration;
using ServiceDesk.Identity.Domain;
using ServiceDesk.Identity.Infrastructure.Seeding;
using ServiceDesk.SharedKernel.Ids;

namespace ServiceDesk.Identity.Tests.Domain;

/// <summary>Security review finding 3: secrets sit behind methods, so serializers never pick them up.</summary>
public sealed class SecretExposureTests
{
    [Fact]
    public void An_issued_invitation_serializes_without_its_token()
    {
        var issued = Invitation.IssueStaff("agent@example.test", [StaffRole.Agent], new UserId(Guid.NewGuid()), new FixedTimeProvider());

        var json = JsonSerializer.Serialize(issued);

        Assert.Contains("\"Invitation\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain(issued.RevealToken(), json, StringComparison.Ordinal);
        Assert.DoesNotContain("Token\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public void First_admin_settings_serialize_without_the_password()
    {
        const string password = "Never-Serialized-Pw-01";
        var settings = FirstAdminSettings.Read(
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Seeding:Admin:Email"] = "admin@example.test",
                ["Seeding:Admin:DisplayName"] = "Ada",
                ["Seeding:Admin:Password"] = password,
            }).Build(),
            userSecretsRoot: null)!;

        var json = JsonSerializer.Serialize(settings);

        Assert.Contains("admin@example.test", json, StringComparison.Ordinal);
        Assert.DoesNotContain(password, json, StringComparison.Ordinal);
        Assert.DoesNotContain(password, settings.ToString(), StringComparison.Ordinal);
    }
}

public sealed class StaffRoleNamesTests
{
    [Theory]
    [InlineData("Agent", StaffRole.Agent)]
    [InlineData("TeamLead", StaffRole.TeamLead)]
    [InlineData("Admin", StaffRole.Admin)]
    public void Parse_accepts_exact_role_names(string name, object expected) =>
        Assert.Equal((StaffRole)expected, StaffRoleNames.Parse(name));

    // Enum.Parse would turn "2" into Admin.
    [Theory]
    [InlineData("2")]
    [InlineData("0")]
    [InlineData("admin")]
    [InlineData("Agent, Admin")]
    [InlineData("")]
    public void Parse_rejects_numbers_other_casing_and_combinations(string name) =>
        Assert.Throws<FormatException>(() => StaffRoleNames.Parse(name));
}
