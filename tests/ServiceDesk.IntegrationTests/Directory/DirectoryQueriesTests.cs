using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ServiceDesk.Directory.Contracts;
using ServiceDesk.IntegrationTests.Seeding;
using ServiceDesk.IntegrationTests.Sql;
using ServiceDesk.SharedKernel.Ids;
using ServiceDesk.SharedKernel.Persistence;

namespace ServiceDesk.IntegrationTests.Directory;

/// <summary>B-017 AC 6 and AC 7: the Directory read contracts, resolved from DI as another module would.</summary>
[Collection(DirectoryCollectionDefinition.Name)]
public sealed class DirectoryQueriesTests(DirectoryDatabase database) : IAsyncLifetime
{
    private ServiceProvider? _services;
    private AsyncServiceScope _scope;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private IDirectoryQueries Queries => _scope.ServiceProvider.GetRequiredService<IDirectoryQueries>();

    public async ValueTask InitializeAsync()
    {
        await database.ResetAsync();
        _services = ModuleServices.Build(database.ConnectionString);
        _scope = _services.CreateAsyncScope();
    }

    public async ValueTask DisposeAsync()
    {
        await _scope.DisposeAsync();
        await _services!.DisposeAsync();
    }

    [Fact]
    public async Task B017_teams_of_users_split_member_of_and_lead_of_including_inactive_teams()
    {
        var network = await database.InsertTeamAsync("Network");
        var hardware = await database.InsertTeamAsync("Hardware");
        var retired = await database.InsertTeamAsync("Retired", isActive: false);
        var alice = new UserId(Guid.NewGuid());
        var bob = new UserId(Guid.NewGuid());
        var nobody = new UserId(Guid.NewGuid());
        await database.InsertMembershipAsync(hardware, alice.Value, isLead: true);
        await database.InsertMembershipAsync(network, alice.Value, isLead: false);
        await database.InsertMembershipAsync(retired, alice.Value, isLead: true);
        await database.InsertMembershipAsync(network, bob.Value, isLead: false);

        var teams = await Queries.GetTeamsOfUsersAsync([alice, bob, nobody, alice], Ct);

        Assert.Equal(3, teams.Count);
        Assert.Equal(Sorted(network, hardware, retired), teams[alice].MemberOf);
        Assert.Equal(Sorted(hardware, retired), teams[alice].LeadOf);
        Assert.Equal([new TeamId(network)], teams[bob].MemberOf);
        Assert.Empty(teams[bob].LeadOf);
        Assert.Same(UserTeams.None, teams[nobody]);
    }

    [Fact]
    public async Task B017_team_lookup_returns_name_and_active_state_and_skips_unknown_ids()
    {
        var network = await database.InsertTeamAsync("Network");
        var retired = await database.InsertTeamAsync("Retired", isActive: false);

        var teams = await Queries.GetTeamsAsync([new(network), new(retired), new(int.MaxValue), new(network)], Ct);

        Assert.Equal(2, teams.Count);
        Assert.Equal(new TeamSummary(new(network), "Network", IsActive: true), teams[new(network)]);
        Assert.Equal(new TeamSummary(new(retired), "Retired", IsActive: false), teams[new(retired)]);
        Assert.False(teams.ContainsKey(new(int.MaxValue)));
    }

    [Fact]
    public async Task B017_organization_lookup_returns_name_type_and_active_state_and_skips_unknown_ids()
    {
        var provider = await database.InsertOrganizationAsync("Provider", "Internal");
        var customer = await database.InsertOrganizationAsync("Contoso", "External", isActive: false);

        var organizations = await Queries.GetOrganizationsAsync([new(provider), new(customer), new(-1)], Ct);

        Assert.Equal(2, organizations.Count);
        Assert.Equal(new OrganizationSummary(new(provider), "Provider", OrganizationType.Internal, IsActive: true), organizations[new(provider)]);
        Assert.Equal(new OrganizationSummary(new(customer), "Contoso", OrganizationType.External, IsActive: false), organizations[new(customer)]);
    }

    [Fact]
    public async Task B017_unknown_ids_only_return_empty_results()
    {
        var stranger = new UserId(Guid.NewGuid());

        Assert.Empty(await Queries.GetTeamsAsync([new(404)], Ct));
        Assert.Empty(await Queries.GetOrganizationsAsync([new(404)], Ct));
        Assert.Same(UserTeams.None, (await Queries.GetTeamsOfUsersAsync([stranger], Ct))[stranger]);
    }

    // Batches far beyond one round trip's worth of IDs still work (SQL Server allows 2,100 parameters).
    [Fact]
    public async Task B017_large_batches_return_every_match()
    {
        var first = await database.InsertTeamAsync("First");
        var last = await database.InsertTeamAsync("Last");
        TeamId[] ids = [new(first), .. Enumerable.Range(1_000_000, 2_500).Select(i => new TeamId(i)), new(last)];

        var teams = await Queries.GetTeamsAsync(ids, Ct);

        Assert.Equal([first, last], teams.Keys.Select(k => k.Value).Order());
    }

    [Fact]
    public async Task B017_queries_track_nothing()
    {
        var team = await database.InsertTeamAsync("Tracked?");
        var organization = await database.InsertOrganizationAsync("Tracked Ltd", "External");
        var user = new UserId(Guid.NewGuid());
        await database.InsertMembershipAsync(team, user.Value, isLead: true);

        await Queries.GetTeamsAsync([new(team)], Ct);
        await Queries.GetOrganizationsAsync([new(organization)], Ct);
        await Queries.GetTeamsOfUsersAsync([user], Ct);

        var registration = Assert.Single(_services!.GetServices<ModuleDbContextRegistration>(), r => r.Schema == "directory");
        var db = (DbContext)_scope.ServiceProvider.GetRequiredService(registration.DbContextType);
        Assert.Empty(db.ChangeTracker.Entries());
    }

    // An empty batch answers without a database: here the server is unreachable.
    [Fact]
    public async Task B017_empty_input_returns_empty_without_touching_the_database()
    {
        await using var services = ModuleServices.Build(SeedingHostFactory.UnreachableConnectionString);
        await using var scope = services.CreateAsyncScope();
        var queries = scope.ServiceProvider.GetRequiredService<IDirectoryQueries>();

        Assert.Empty(await queries.GetTeamsOfUsersAsync([], Ct));
        Assert.Empty(await queries.GetTeamsAsync([], Ct));
        Assert.Empty(await queries.GetOrganizationsAsync([], Ct));
    }

    private static TeamId[] Sorted(params int[] ids) => [.. ids.Order().Select(i => new TeamId(i))];
}
