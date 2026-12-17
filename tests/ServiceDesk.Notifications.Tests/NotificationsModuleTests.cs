using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using ServiceDesk.Notifications.Application;
using ServiceDesk.Notifications.Contracts;
using ServiceDesk.Notifications.Infrastructure;
using ServiceDesk.SharedKernel.Persistence;

namespace ServiceDesk.Notifications.Tests;

public sealed class NotificationsModuleTests
{
    [Fact]
    public void AddNotificationsModule_EmptyConfiguration_RegistersServicesWithoutError()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();

        // What every host provides.
        services.AddLogging();
        services.AddSingleton<IHostEnvironment>(new HostingEnvironment { EnvironmentName = Environments.Production });
        var returned = services.AddNotificationsModule(configuration);

        Assert.Same(services, returned);
        using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }

    [Fact]
    public void B013_module_registers_its_context_without_an_outbox_and_both_background_jobs()
    {
        var services = new ServiceCollection();
        services.AddNotificationsModule(new ConfigurationBuilder().Build());

        var registration = Assert.Single(services, d => d.ImplementationInstance is ModuleDbContextRegistration).ImplementationInstance;
        Assert.Equal(new ModuleDbContextRegistration(typeof(NotificationsDbContext), "notifications"), registration);
        Assert.DoesNotContain(services, d => d.ServiceType == typeof(SharedKernel.Outbox.OutboxRegistration));
        Assert.Equal(2, services.Count(d => d.ServiceType == typeof(IHostedService)));
        Assert.Contains(services, d => d.ServiceType == typeof(IAuthEmailSender) && d.Lifetime == ServiceLifetime.Scoped);
        Assert.Contains(services, d => d.ServiceType == typeof(IEmailTransport) && d.ImplementationType == typeof(MailKitEmailTransport));
    }
}
