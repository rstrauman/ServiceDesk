using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using ServiceDesk.IntegrationTests.Http;

namespace ServiceDesk.IntegrationTests.Identity;

/// <summary>
/// D-049: <c>Identity:AuditEmailHashKey</c> is checked by <c>ValidateIdentityModule</c> right after <c>Build()</c>,
/// through the real Program. No database needed.
/// </summary>
public sealed class IdentityStartupTests(ProductionHostFactory production) : IClassFixture<ProductionHostFactory>
{
    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void D049_a_missing_audit_email_key_stops_startup_outside_Development(string environment)
    {
        using var factory = production.WithWebHostBuilder(b => b
            .UseEnvironment(environment)
            .ConfigureAppConfiguration(c => c.AddInMemoryCollection(new Dictionary<string, string?> { [TestSecrets.AuditEmailHashKeySetting] = string.Empty })));

        var error = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains(Flatten(error), e => e.GetType().Name == "IdentityConfigurationException"
            && e.Message.StartsWith($"Identity:AuditEmailHashKey is not set (environment: {environment}).", StringComparison.Ordinal));
    }

    [Fact]
    public void D049_an_audit_email_key_in_appsettings_stops_startup_without_revealing_it()
    {
        var folder = System.IO.Directory.CreateTempSubdirectory("sd-identity-key-");
        try
        {
            var file = Path.Combine(folder.FullName, "appsettings.Production.json");
            File.WriteAllText(file, $$"""{ "Identity": { "AuditEmailHashKey": "{{TestSecrets.AuditEmailHashKey}}" } }""");
            using var factory = production.WithWebHostBuilder(b => b.ConfigureAppConfiguration(c => c.AddJsonFile(file)));

            var error = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

            Assert.Contains(Flatten(error), e => e.Message.StartsWith("Identity:AuditEmailHashKey is set in appsettings.Production.json.", StringComparison.Ordinal));
            Assert.All(Flatten(error), e => Assert.DoesNotContain(TestSecrets.AuditEmailHashKey, e.Message, StringComparison.Ordinal));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task D049_Production_starts_with_a_key_from_in_memory_configuration()
    {
        using var client = production.CreateClient();

        using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // No key configured: Development uses the fixed stand-in and starts.
    [Fact]
    public async Task D049_Development_starts_without_a_key()
    {
        using var development = new ServiceDeskFactory();
        using var factory = development.WithWebHostBuilder(b => b.ConfigureAppConfiguration(c =>
            c.AddInMemoryCollection(new Dictionary<string, string?> { [TestSecrets.AuditEmailHashKeySetting] = string.Empty })));
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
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
