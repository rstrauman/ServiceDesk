using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Options;
using ServiceDesk.Notifications.Application;
using ServiceDesk.Notifications.Domain;

namespace ServiceDesk.Notifications.Tests.Application;

/// <summary>B-013 AC 6 (D-047, SECURITY §5): outside Development, SMTP must use TLS. The Host-level startup tests are in the integration tests.</summary>
public sealed class SmtpTlsGuardTests
{
    private const string _password = "Smtp-Pa55-9c1e";

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void D047_outside_development_Security_None_fails_validation_without_secrets(string environment)
    {
        using var services = Build(environment, "None");

        var error = Assert.Throws<OptionsValidationException>(() => services.ValidateNotificationsModule());

        Assert.Contains("Email:Smtp:Security is None", error.Message, StringComparison.Ordinal);
        Assert.Contains($"environment: {environment}", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(_password, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("smtp.example.test", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("mailer@example.test", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Production", "StartTls")]
    [InlineData("Production", "SslOnConnect")]
    [InlineData("Staging", "StartTls")]
    [InlineData("Development", "None")]
    [InlineData("Development", "StartTls")]
    public void D047_TLS_modes_pass_everywhere_and_None_only_in_development(string environment, string security)
    {
        using var services = Build(environment, security);

        services.ValidateNotificationsModule();
    }

    [Fact]
    public void D047_empty_security_fails_startup_instead_of_falling_back_to_plain_text()
    {
        using var services = Build("Production", string.Empty);

        Assert.Throws<InvalidOperationException>(() => services.ValidateNotificationsModule());
    }

    [Fact]
    public void D047_unset_or_null_security_means_StartTls_so_an_unconfigured_production_host_passes()
    {
        using var services = Build("Production", security: null);

        services.ValidateNotificationsModule();
        Assert.Equal(SmtpSecurity.StartTls, services.GetRequiredService<IOptions<EmailOptions>>().Value.Smtp.Security);
    }

    [Theory]
    [InlineData("Development", "7")]
    [InlineData("Production", "7")]
    public void An_undefined_security_value_fails_validation(string environment, string security)
    {
        using var services = Build(environment, security);

        var error = Assert.Throws<OptionsValidationException>(() => services.ValidateNotificationsModule());

        Assert.Contains("Email:Smtp:Security must be", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Email:SweepInterval", "00:00:00")]
    [InlineData("Email:MaxAttempts", "0")]
    [InlineData("Email:BatchSize", "0")]
    [InlineData("Email:RetentionInterval", "-00:01:00")]
    [InlineData("Email:SentBodyRetention", "00:00:00")]
    [InlineData("Email:RetryDelays:0", "00:00:00")]
    [InlineData("Email:Smtp:Port", "0")]
    public void Invalid_settings_fail_validation(string key, string value)
    {
        using var services = Build("Development", "None", new() { [key] = value });

        Assert.Throws<OptionsValidationException>(() => services.ValidateNotificationsModule());
    }

    [Fact]
    public void Configured_retry_delays_replace_the_default_schedule()
    {
        using var services = Build("Development", "None", new() { ["Email:RetryDelays:0"] = "00:00:10", ["Email:RetryDelays:1"] = "00:00:20" });

        var options = services.GetRequiredService<IOptions<EmailOptions>>().Value;

        Assert.Equal([TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(20)], options.RetrySchedule().Delays);
        Assert.Equal(EmailRetrySchedule.Default.Delays, new EmailOptions().RetrySchedule().Delays);
    }

    private static ServiceProvider Build(string environment, string? security, Dictionary<string, string?>? extra = null)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Email:Smtp:Host"] = "smtp.example.test",
            ["Email:Smtp:User"] = "mailer@example.test",
            ["Email:Smtp:Password"] = _password,
            ["Email:Smtp:Security"] = security,
        };
        foreach (var (key, value) in extra ?? [])
        {
            settings[key] = value;
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IHostEnvironment>(new HostingEnvironment { EnvironmentName = environment });
        services.AddNotificationsModule(configuration);
        return services.BuildServiceProvider();
    }
}
