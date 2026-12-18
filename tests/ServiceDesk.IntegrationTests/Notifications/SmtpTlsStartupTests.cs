using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using ServiceDesk.IntegrationTests.Http;

namespace ServiceDesk.IntegrationTests.Notifications;

/// <summary>
/// B-013 AC 6 (D-047, SECURITY §5): outside Development the real Program refuses to start unless SMTP uses TLS, and
/// (D-048) unless <c>Email:Smtp:Host</c> and <c>From</c> are set.
/// </summary>
public sealed class SmtpTlsStartupTests(ProductionHostFactory production, ServiceDeskFactory development)
    : IClassFixture<ProductionHostFactory>, IClassFixture<ServiceDeskFactory>
{
    private const string _password = "Smtp-Pa55-4d2a";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void D047_startup_outside_development_fails_when_SMTP_has_no_TLS(string environment)
    {
        using var factory = Configure(production, environment, "None");

        var error = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        var refusal = Assert.Single(Flatten(error).OfType<OptionsValidationException>());
        Assert.Contains("Email:Smtp:Security is None", refusal.Message, StringComparison.Ordinal);
        Assert.Contains($"environment: {environment}", refusal.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(_password, refusal.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("smtp.example.test", refusal.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Production", "StartTls")]
    [InlineData("Production", "SslOnConnect")]
    [InlineData("Staging", "StartTls")]
    public async Task D047_startup_outside_development_succeeds_with_TLS(string environment, string security)
    {
        using var factory = Configure(production, environment, security);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("Production", "Email:Smtp:Host", "", "Email:Smtp:Host is not set")]
    [InlineData("Staging", "Email:Smtp:Host", " ", "Email:Smtp:Host is not set")]
    [InlineData("Production", "Email:Smtp:From", "", "Email:Smtp:From is not set to one email address")]
    [InlineData("Staging", "Email:Smtp:From", "a@example.test; b@example.test", "Email:Smtp:From is not set to one email address")]
    public void D048_startup_outside_development_fails_without_SMTP_host_or_sender(string environment, string key, string value, string expected)
    {
        using var factory = Configure(production, environment, "StartTls")
            .WithWebHostBuilder(b => b.ConfigureAppConfiguration(c => c.AddInMemoryCollection(new Dictionary<string, string?> { [key] = value })));

        var error = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        var refusal = Assert.Single(Flatten(error).OfType<OptionsValidationException>());
        Assert.Contains(expected, refusal.Message, StringComparison.Ordinal);
        Assert.Contains($"environment: {environment}", refusal.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(_password, refusal.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("smtp.example.test", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task D048_development_starts_without_SMTP_host_or_sender()
    {
        using var factory = development.WithWebHostBuilder(b => b.ConfigureAppConfiguration(c =>
            c.AddInMemoryCollection(new Dictionary<string, string?> { ["Email:Smtp:Host"] = "", ["Email:Smtp:From"] = "" })));
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task D047_development_may_use_Mailpit_without_TLS()
    {
        // appsettings.Development.json: localhost:1025, Security=None.
        using var client = development.CreateClient();

        using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static WebApplicationFactory<Program> Configure(ProductionHostFactory factory, string environment, string security) =>
        factory.WithWebHostBuilder(b => b
            .UseEnvironment(environment)
            .ConfigureAppConfiguration(c => c.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Email:Smtp:Host"] = "smtp.example.test",
                ["Email:Smtp:From"] = "ServiceDesk <noreply@example.test>",
                ["Email:Smtp:User"] = "mailer",
                ["Email:Smtp:Password"] = _password,
                ["Email:Smtp:Security"] = security,
            })));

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
