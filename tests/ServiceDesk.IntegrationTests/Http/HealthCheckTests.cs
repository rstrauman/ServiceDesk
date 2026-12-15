using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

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

    private WebApplicationFactory<Program> WithConnectionString(string connectionString) =>
        factory.WithWebHostBuilder(b => b.ConfigureAppConfiguration(c =>
            c.AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:ServiceDesk"] = connectionString })));
}
