using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ServiceDesk.Configuration.Tests;

public sealed class ConfigurationModuleTests
{
    [Fact]
    public void AddConfigurationModule_EmptyConfiguration_RegistersServicesWithoutError()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();

        var returned = services.AddConfigurationModule(configuration);

        Assert.Same(services, returned);
        using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }
}
