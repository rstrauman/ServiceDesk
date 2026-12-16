using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using ServiceDesk.Host.Http;
using ServiceDesk.IntegrationTests.Outbox;

namespace ServiceDesk.IntegrationTests.Http;

/// <summary>ARCHITECTURE §3.5 health checks against the local SQL Server (TESTING §3).</summary>
public sealed class HealthCheckTests(ServiceDeskFactory factory) : IClassFixture<ServiceDeskFactory>
{
    private const string _defaultTestSql = @"Server=.\SQLEXPRESS;Database=master;Integrated Security=True;TrustServerCertificate=True";
    private const string _unreachableSql = "Server=tcp:127.0.0.1,1;Database=master;Integrated Security=True;TrustServerCertificate=True;Connect Timeout=1";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string TestSql =>
        Environment.GetEnvironmentVariable("SERVICEDESK_TEST_SQL") is { Length: > 0 } fromEnv ? fromEnv : _defaultTestSql;

    [Fact]
    public async Task HealthLive_DatabaseUnreachable_Returns200()
    {
        using var client = WithConnectionString(_unreachableSql).CreateClient();

        using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync(Ct));
        Assert.True(response.Headers.CacheControl?.NoStore);
    }

    [Fact]
    public async Task HealthReady_SqlServerReachable_Returns200()
    {
        using var client = WithConnectionString(TestSql).CreateClient();

        using var response = await client.GetAsync(new Uri("/health/ready", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync(Ct));
        Assert.True(response.Headers.CacheControl?.NoStore);
    }

    [Fact]
    public async Task HealthReady_SqlServerUnreachable_Returns503WithoutDetails()
    {
        using var client = WithConnectionString(_unreachableSql).CreateClient();

        using var response = await client.GetAsync(new Uri("/health/ready", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("Unhealthy", await response.Content.ReadAsStringAsync(Ct));
        Assert.True(response.Headers.CacheControl?.NoStore);
    }

    [Fact]
    public void B005_ready_check_is_the_sql_server_check_cached_for_10_seconds()
    {
        var cached = factory.Services.GetRequiredService<CachedHealthCheck>();

        Assert.Equal(TimeSpan.FromSeconds(10), cached.Ttl);
        Assert.IsType<SqlServerHealthCheck>(cached.Inner);
    }

    [Theory]
    [InlineData(true, HttpStatusCode.OK)]
    [InlineData(false, HttpStatusCode.ServiceUnavailable)]
    public async Task B005_ready_result_is_cached_for_10_seconds(bool healthy, HttpStatusCode status)
    {
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.Zero));
        var probe = new CountingHealthCheck(healthy);
        using var client = WithProbe(probe, clock).CreateClient();

        for (var i = 0; i < 3; i++)
        {
            await AssertReadyAsync(client, status);
        }

        Assert.Equal(1, probe.Calls);

        clock.Advance(TimeSpan.FromSeconds(9.9));
        await AssertReadyAsync(client, status);
        Assert.Equal(1, probe.Calls);

        clock.Advance(TimeSpan.FromSeconds(0.1));
        await AssertReadyAsync(client, status);
        Assert.Equal(2, probe.Calls);
    }

    [Fact]
    public async Task B005_concurrent_ready_calls_share_one_database_round_trip()
    {
        var probe = new CountingHealthCheck(healthy: true, delay: TimeSpan.FromMilliseconds(200));
        using var client = WithProbe(probe, new ManualTimeProvider(DateTimeOffset.UnixEpoch)).CreateClient();

        await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => AssertReadyAsync(client, HttpStatusCode.OK)));

        Assert.Equal(1, probe.Calls);
    }

    private static async Task AssertReadyAsync(HttpClient client, HttpStatusCode status)
    {
        using var response = await client.GetAsync(new Uri("/health/ready", UriKind.Relative), Ct);
        Assert.Equal(status, response.StatusCode);
    }

    /// <summary>Swaps only the database probe and the clock; the cache and its registration are the real ones.</summary>
    private WebApplicationFactory<Program> WithProbe(IHealthCheck probe, TimeProvider clock) =>
        factory.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
        {
            s.AddKeyedSingleton("sqlserver", probe);
            s.AddSingleton(clock);
        }));

    private WebApplicationFactory<Program> WithConnectionString(string connectionString) =>
        factory.WithWebHostBuilder(b => b.ConfigureAppConfiguration(c =>
            c.AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:ServiceDesk"] = connectionString })));
}

internal sealed class CountingHealthCheck(bool healthy, TimeSpan delay = default) : IHealthCheck
{
    private int _calls;

    public int Calls => Volatile.Read(ref _calls);

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _calls);
        await Task.Delay(delay, cancellationToken);
        return healthy ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy("down");
    }
}
