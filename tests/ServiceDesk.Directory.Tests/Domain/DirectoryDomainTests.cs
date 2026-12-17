using ServiceDesk.Directory.Contracts;
using ServiceDesk.Directory.Domain;
using ServiceDesk.SharedKernel.Ids;

namespace ServiceDesk.Directory.Tests.Domain;

public sealed class DirectoryDomainTests
{
    // A non-UTC offset: the stored value must still be UTC.
    private static readonly FixedTimeProvider _time = new(new DateTimeOffset(2026, 12, 17, 10, 0, 0, TimeSpan.FromHours(2)));
    private static readonly DateTime _utcNow = new(2026, 12, 17, 8, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Team_Create_trims_and_is_active_with_UTC_CreatedAt_from_the_TimeProvider()
    {
        var team = Team.Create("  Service Desk ", "  First line  ", _time);

        Assert.Equal("Service Desk", team.Name);
        Assert.Equal("First line", team.Description);
        Assert.True(team.IsActive);
        Assert.Equal(_utcNow, team.CreatedAt);
        Assert.Equal(DateTimeKind.Utc, team.CreatedAt.Kind);
        Assert.Equal(default, team.Id);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Team_Create_blank_description_is_null(string? description) =>
        Assert.Null(Team.Create("Network", description, _time).Description);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Team_Create_requires_a_name(string? name) =>
        Assert.Equal("name", Assert.Throws<ArgumentException>(() => Team.Create(name!, null, _time)).ParamName);

    [Fact]
    public void Team_Create_enforces_the_column_lengths()
    {
        Assert.Equal(Team.NameMaxLength, Team.Create(new string('n', Team.NameMaxLength), null, _time).Name.Length);
        Assert.Equal("name", Assert.Throws<ArgumentException>(() => Team.Create(new string('n', Team.NameMaxLength + 1), null, _time)).ParamName);
        Assert.Equal("description", Assert.Throws<ArgumentException>(() => Team.Create("Network", new string('d', Team.DescriptionMaxLength + 1), _time)).ParamName);
    }

    [Theory]
    [InlineData(OrganizationType.Internal)]
    [InlineData(OrganizationType.External)]
    public void Organization_Create_is_active_with_UTC_CreatedAt(OrganizationType type)
    {
        var organization = Organization.Create(" Contoso ", type, _time);

        Assert.Equal("Contoso", organization.Name);
        Assert.Equal(type, organization.Type);
        Assert.True(organization.IsActive);
        Assert.Equal(_utcNow, organization.CreatedAt);
    }

    [Fact]
    public void Organization_Create_rejects_an_undefined_type_and_a_long_name()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Organization.Create("Contoso", (OrganizationType)7, _time));
        Assert.Throws<ArgumentException>(() => Organization.Create(new string('o', Organization.NameMaxLength + 1), OrganizationType.External, _time));
    }

    [Fact]
    public void TeamMembership_Create_records_lead_and_UTC_AddedAt()
    {
        var user = new UserId(Guid.NewGuid());

        var membership = TeamMembership.Create(new TeamId(3), user, isLead: true, _time);

        Assert.Equal(new TeamId(3), membership.TeamId);
        Assert.Equal(user, membership.UserId);
        Assert.True(membership.IsLead);
        Assert.Equal(_utcNow, membership.AddedAt);
    }

    [Fact]
    public void TeamMembership_Create_requires_an_existing_team_and_user()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => TeamMembership.Create(default, new UserId(Guid.NewGuid()), false, _time));
        Assert.Throws<ArgumentOutOfRangeException>(() => TeamMembership.Create(new TeamId(1), default, false, _time));
    }
}
