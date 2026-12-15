using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ServiceDesk.Directory.Tests;

public sealed class DirectoryModuleTests
{
    [Fact]
    public void AddDirectoryModule_EmptyConfiguration_RegistersServicesWithoutError()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();

        var returned = services.AddDirectoryModule(configuration);

        Assert.Same(services, returned);
        using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }
}
