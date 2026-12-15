using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ServiceDesk.Notifications.Tests;

public sealed class NotificationsModuleTests
{
    [Fact]
    public void AddNotificationsModule_EmptyConfiguration_RegistersServicesWithoutError()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();

        var returned = services.AddNotificationsModule(configuration);

        Assert.Same(services, returned);
        using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }
}
