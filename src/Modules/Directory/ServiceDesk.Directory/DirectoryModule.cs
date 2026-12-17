using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ServiceDesk.Directory.Contracts;
using ServiceDesk.Directory.Infrastructure;
using ServiceDesk.SharedKernel.Persistence;

namespace ServiceDesk.Directory;

/// <summary>Composition entry point for the Directory module (ARCHITECTURE §2.3).</summary>
public static class DirectoryModule
{
    public static IServiceCollection AddDirectoryModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddModuleDbContext<DirectoryDbContext>(DirectoryDbContext.SchemaName);
        services.AddScoped<IDirectoryQueries, DirectoryQueries>();
        return services;
    }

    /// <param name="api">The <c>/api</c> route group created by the Host.</param>
    public static IEndpointRouteBuilder MapDirectoryEndpoints(this IEndpointRouteBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);
        return api;
    }
}
