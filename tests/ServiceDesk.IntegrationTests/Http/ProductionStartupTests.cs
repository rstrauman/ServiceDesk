using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;

namespace ServiceDesk.IntegrationTests.Http;

/// <summary>B-005 AC 7 (D-045): Production refuses to start without SQL Server certificate validation.</summary>
public sealed class ProductionStartupTests(ProductionHostFactory production, ServiceDeskFactory development)
    : IClassFixture<ProductionHostFactory>, IClassFixture<ServiceDeskFactory>
{
    private const string _trusting = "Server=tcp:db.example.test,1433;Database=ServiceDesk;User ID=app;Password=x;Encrypt=True;TrustServerCertificate=True";
    private const string _validating = "Server=tcp:db.example.test,1433;Database=ServiceDesk;User ID=app;Password=x;Encrypt=True;TrustServerCertificate=False";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(_trusting)]
    [InlineData("Server=db.example.test;Database=ServiceDesk;Integrated Security=True;Trust Server Certificate=true")]
    public void B005_production_startup_fails_when_the_server_certificate_is_trusted(string connectionString)
    {
        using var factory = production.WithConnectionString(connectionString);

        var error = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains(Flatten(error), e => e is InvalidOperationException && e.Message.Contains("TrustServerCertificate", StringComparison.Ordinal));
    }

    [Fact]
    public async Task B005_production_starts_when_the_server_certificate_is_validated()
    {
        using var factory = production.WithConnectionString(_validating);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task B005_development_may_trust_the_server_certificate()
    {
        using var factory = development.WithWebHostBuilder(b => b.ConfigureAppConfiguration(c =>
            c.AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:ServiceDesk"] = _trusting })));
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static IEnumerable<Exception> Flatten(Exception error)
    {
        for (Exception? e = error; e is not null; e = e.InnerException)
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
