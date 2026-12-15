using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ServiceDesk.Ticketing.Tests;

public sealed class TicketingModuleTests
{
    [Fact]
    public void AddTicketingModule_EmptyConfiguration_RegistersServicesWithoutError()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();

        var returned = services.AddTicketingModule(configuration);

        Assert.Same(services, returned);
        using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }
}
