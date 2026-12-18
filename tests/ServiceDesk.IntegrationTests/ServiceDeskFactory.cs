using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ServiceDesk.IntegrationTests;

/// <summary>Boots the real Host in the Development environment, with in-memory Data Protection keys.</summary>
public sealed class ServiceDeskFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder.UseEnvironment("Development").UseInMemoryDataProtectionKeys();
}
