using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ServiceDesk.Identity.Application;
using ServiceDesk.Identity.Contracts;
using ServiceDesk.Identity.Domain;
using ServiceDesk.Identity.Infrastructure;
using ServiceDesk.Identity.Infrastructure.Seeding;
using ServiceDesk.SharedKernel.Persistence;
using ServiceDesk.SharedKernel.Seeding;

namespace ServiceDesk.Identity.Tests;

public sealed class IdentityModuleTests
{
    [Fact]
    public void AddIdentityModule_EmptyConfiguration_RegistersServicesWithoutError()
    {
        var configuration = new ConfigurationBuilder().Build();
        var services = new ServiceCollection().AddLogging().AddSingleton<IConfiguration>(configuration); // As every host has.
        services.AddScoped<ServiceDesk.Directory.Contracts.IDirectoryQueries, NoDirectory>(); // The Directory module's contract, used by /me.
        services.AddScoped<ServiceDesk.Notifications.Contracts.IAuthEmailSender, CapturingAuthEmailSender>(); // Notifications' contract, for registration.

        var returned = services.AddIdentityModule(configuration);

        Assert.Same(services, returned);
        using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }

    [Fact]
    public void AddIdentityModule_registers_the_context_in_the_identity_schema_without_an_outbox()
    {
        var services = new ServiceCollection().AddLogging().AddIdentityModule(new ConfigurationBuilder().Build());

        var registration = Assert.Single(services, d => d.ServiceType == typeof(ModuleDbContextRegistration));
        Assert.Equal(new ModuleDbContextRegistration(typeof(IdentityDbContext), "identity"), registration.ImplementationInstance);
    }

    [Fact]
    public void AddIdentityModule_registers_the_roles_seeder_before_the_first_admin_seeder()
    {
        using var services = IdentityServices.Build();
        using var scope = services.CreateScope();

        var seeders = services.GetServices<ReferenceSeederRegistration>()
            .Select(r => (IReferenceSeeder)scope.ServiceProvider.GetRequiredService(r.SeederType))
            .OrderBy(s => s.Order)
            .Select(s => s.Name);

        Assert.Equal([RolesSeeder.SeederName, FirstAdminSeeder.SeederName], seeders);
    }

    [Fact]
    public void AddIdentityModule_resolves_the_contracts_and_Identity_managers()
    {
        using var services = IdentityServices.Build();
        using var scope = services.CreateScope();

        Assert.IsType<IdentityQueries>(scope.ServiceProvider.GetRequiredService<IIdentityQueries>());
        Assert.IsType<AuthAuditWriter>(scope.ServiceProvider.GetRequiredService<IAuthAuditWriter>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<UserManager<User>>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>());
        Assert.Contains(scope.ServiceProvider.GetRequiredService<UserManager<User>>().PasswordValidators, v => v is MaximumLengthPasswordValidator);
    }
}
