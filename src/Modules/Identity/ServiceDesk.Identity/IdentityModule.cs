using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ServiceDesk.Identity.Application;
using ServiceDesk.Identity.Contracts;
using ServiceDesk.Identity.Domain;
using ServiceDesk.Identity.Infrastructure;
using ServiceDesk.Identity.Infrastructure.Seeding;
using ServiceDesk.SharedKernel.Persistence;
using ServiceDesk.SharedKernel.Seeding;

namespace ServiceDesk.Identity;

/// <summary>Composition entry point for the Identity module (ARCHITECTURE §2.3).</summary>
public static class IdentityModule
{
    public static IServiceCollection AddIdentityModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.TryAddSingleton(TimeProvider.System);
        services.AddModuleDbContext<IdentityDbContext>(IdentityDbContext.SchemaName);

        // ASP.NET Core Identity's user and role managers on the module's context, with the SECURITY §2.2 policy.
        // Sign-in, cookies and token providers come with the stories that use them (B-012, B-014, B-015).
        services.AddIdentityCore<User>(CredentialPolicy.Configure)
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<IdentityDbContext>()
            .AddPasswordValidator<MaximumLengthPasswordValidator>();

        services.AddScoped<IIdentityQueries, IdentityQueries>();
        services.AddScoped<IAuthAuditWriter, AuthAuditWriter>();

        services.AddReferenceSeeder<RolesSeeder>();
        services.AddReferenceSeeder<FirstAdminSeeder>();
        return services;
    }

    /// <param name="api">The <c>/api</c> route group created by the Host.</param>
    public static IEndpointRouteBuilder MapIdentityEndpoints(this IEndpointRouteBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);
        return api;
    }
}
