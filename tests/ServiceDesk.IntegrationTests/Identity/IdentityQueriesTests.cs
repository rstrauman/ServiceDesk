using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ServiceDesk.Identity.Contracts;
using ServiceDesk.IntegrationTests.Seeding;
using ServiceDesk.IntegrationTests.Sql;
using ServiceDesk.SharedKernel.Ids;
using ServiceDesk.SharedKernel.Persistence;

namespace ServiceDesk.IntegrationTests.Identity;

/// <summary>B-011 AC 8: the Identity read contracts, resolved from DI as another module would.</summary>
[Collection(IdentityCollectionDefinition.Name)]
public sealed class IdentityQueriesTests(IdentityDatabase database) : IAsyncLifetime
{
    private ServiceProvider? _services;
    private AsyncServiceScope _scope;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private IIdentityQueries Queries => _scope.ServiceProvider.GetRequiredService<IIdentityQueries>();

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
    public async Task B011_user_lookup_returns_name_kind_and_active_state_and_skips_unknown_ids()
    {
        var agent = new UserId(await database.InsertUserAsync("agent@example.test", "Staff", displayName: "Ann Agent"));
        var gone = new UserId(await database.InsertUserAsync("gone@example.test", "Requester", 4, "Gil Gone", isActive: false));
        var stranger = new UserId(Guid.NewGuid());

        var users = await Queries.GetUsersAsync([agent, gone, stranger, agent], Ct);

        Assert.Equal(2, users.Count);
        Assert.Equal(new UserSummary(agent, "Ann Agent", UserKind.Staff, IsActive: true), users[agent]);
        Assert.Equal(new UserSummary(gone, "Gil Gone", UserKind.Requester, IsActive: false), users[gone]);
        Assert.False(users.ContainsKey(stranger));
    }

    [Fact]
    public async Task B011_organization_lookup_returns_the_organization_or_null_and_skips_unknown_ids()
    {
        var member = new UserId(await database.InsertUserAsync("member@example.test", "Requester", organizationId: 12));
        var consumer = new UserId(await database.InsertUserAsync("consumer@example.test", "Requester"));
        var staff = new UserId(await database.InsertUserAsync("staff@example.test", "Staff"));
        var stranger = new UserId(Guid.NewGuid());

        var organizations = await Queries.GetOrganizationsOfUsersAsync([member, consumer, staff, stranger], Ct);

        Assert.Equal(3, organizations.Count);
        Assert.Equal(12, organizations[member]);
        Assert.Null(organizations[consumer]);
        Assert.Null(organizations[staff]);
        Assert.False(organizations.ContainsKey(stranger));
    }

    // Batches far beyond one round trip's worth of IDs still work (SQL Server allows 2,100 parameters).
    [Fact]
    public async Task B011_large_batches_return_every_match()
    {
        var first = new UserId(await database.InsertUserAsync("first@example.test"));
        var last = new UserId(await database.InsertUserAsync("last@example.test", "Requester", organizationId: 3));
        UserId[] ids = [first, .. Enumerable.Range(0, 2_500).Select(_ => new UserId(Guid.NewGuid())), last];

        var users = await Queries.GetUsersAsync(ids, Ct);
        var organizations = await Queries.GetOrganizationsOfUsersAsync(ids, Ct);

        Assert.Equal(new[] { first.Value, last.Value }.Order(), users.Keys.Select(k => k.Value).Order());
        Assert.Equal(new[] { first.Value, last.Value }.Order(), organizations.Keys.Select(k => k.Value).Order());
    }

    [Fact]
    public async Task B011_queries_track_nothing()
    {
        var user = new UserId(await database.InsertUserAsync("tracked@example.test"));

        await Queries.GetUsersAsync([user], Ct);
        await Queries.GetOrganizationsOfUsersAsync([user], Ct);

        var registration = Assert.Single(_services!.GetServices<ModuleDbContextRegistration>(), r => r.Schema == "identity");
        var db = (DbContext)_scope.ServiceProvider.GetRequiredService(registration.DbContextType);
        Assert.Empty(db.ChangeTracker.Entries());
    }

    // An empty batch answers without a database: here the server is unreachable.
    [Fact]
    public async Task B011_empty_input_returns_empty_without_touching_the_database()
    {
        await using var services = ModuleServices.Build(SeedingHostFactory.UnreachableConnectionString);
        await using var scope = services.CreateAsyncScope();
        var queries = scope.ServiceProvider.GetRequiredService<IIdentityQueries>();

        Assert.Empty(await queries.GetUsersAsync([], Ct));
        Assert.Empty(await queries.GetOrganizationsOfUsersAsync([], Ct));
    }
}
