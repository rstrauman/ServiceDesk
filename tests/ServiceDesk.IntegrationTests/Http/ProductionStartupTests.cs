using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;

namespace ServiceDesk.IntegrationTests.Http;

/// <summary>B-005 AC 7 (D-045, amended): outside Development, startup fails without an encrypted, certificate-validated SQL connection.</summary>
public sealed class ProductionStartupTests(ProductionHostFactory production, ServiceDeskFactory development)
    : IClassFixture<ProductionHostFactory>, IClassFixture<ServiceDeskFactory>
{
    private const string _secret = "S3cret-Pa55-1f9b";
    private const string _base = $"Server=tcp:db.example.test,1433;Database=ServiceDesk;User ID=app;Password={_secret};";
    private const string _trusting = _base + "Encrypt=True;TrustServerCertificate=True";
    private const string _validating = _base + "Encrypt=True;TrustServerCertificate=False";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("Production", _trusting, "TrustServerCertificate=True")]
    [InlineData("Production", "Server=db.example.test;Database=ServiceDesk;Integrated Security=True;Trust Server Certificate=true", "TrustServerCertificate=True")]
    [InlineData("Staging", _trusting, "TrustServerCertificate=True")]
    [InlineData("Production", _base + "Encrypt=False", "Encrypt=False")]
    [InlineData("Production", _base + "Encrypt=Optional", "Encrypt=False")] // SqlClient treats Optional as False
    [InlineData("Staging", _base + "Encrypt=False", "Encrypt=False")]
    public void B005_startup_outside_development_fails_without_an_encrypted_validated_connection(string environment, string connectionString, string setting)
    {
        using var factory = production.WithConnectionString(connectionString).WithWebHostBuilder(b => b.UseEnvironment(environment));

        var error = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        var refusal = Assert.Single(Flatten(error), e => e is InvalidOperationException && e.Message.StartsWith("ConnectionStrings:ServiceDesk", StringComparison.Ordinal));
        Assert.Contains(setting, refusal.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(_secret, refusal.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("db.example.test", refusal.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Production", _validating)]
    [InlineData("Production", _base + "Encrypt=Strict")]
    [InlineData("Staging", _validating)]
    public async Task B005_startup_outside_development_succeeds_with_an_encrypted_validated_connection(string environment, string connectionString)
    {
        using var factory = production.WithConnectionString(connectionString).WithWebHostBuilder(b => b.UseEnvironment(environment));
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData(_trusting)]
    [InlineData(_base + "Encrypt=False")]
    public async Task B005_development_may_skip_encryption_and_certificate_validation(string connectionString)
    {
        using var factory = development.WithWebHostBuilder(b => b.ConfigureAppConfiguration(c =>
            c.AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:ServiceDesk"] = connectionString })));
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
