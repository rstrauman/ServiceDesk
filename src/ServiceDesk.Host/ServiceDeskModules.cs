using ServiceDesk.Configuration;
using ServiceDesk.Directory;
using ServiceDesk.Identity;
using ServiceDesk.Notifications;
using ServiceDesk.Ticketing;

namespace ServiceDesk.Host;

/// <summary>
/// The module list, in one place: Program and the test tooling (test databases, the pending-model-changes check)
/// register exactly the same modules.
/// </summary>
public static class ServiceDeskModules
{
    public static IServiceCollection AddServiceDeskModules(this IServiceCollection services, IConfiguration configuration) =>
        services
            .AddIdentityModule(configuration)
            .AddDirectoryModule(configuration)
            .AddTicketingModule(configuration)
            .AddConfigurationModule(configuration)
            .AddNotificationsModule(configuration);

    /// <param name="api">The <c>/api</c> route group.</param>
    public static IEndpointRouteBuilder MapServiceDeskModules(this IEndpointRouteBuilder api)
    {
        api.MapIdentityEndpoints();
        api.MapDirectoryEndpoints();
        api.MapTicketingEndpoints();
        api.MapConfigurationEndpoints();
        api.MapNotificationsEndpoints();
        return api;
    }
}
