using System.Reflection;
using ServiceDesk.Configuration;
using ServiceDesk.Directory;
using ServiceDesk.Host.Seeding;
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

    /// <summary>
    /// The modules' middleware, which runs after routing and before authentication (<c>UseServiceDeskHttp</c> calls
    /// it): Identity sets a sign-in request's session cookie aside (B-012).
    /// </summary>
    public static IApplicationBuilder UseServiceDeskModules(this IApplicationBuilder app) => app.UseIdentityModule();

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

    /// <summary>
    /// Checks the modules' own settings right after <c>Build()</c>, before the host runs (the
    /// <c>ValidateLocalFileStorage</c> pattern), e.g. the D-047 SMTP TLS guard. Skipped for the build-time OpenAPI export.
    /// </summary>
    public static WebApplication ValidateServiceDeskModules(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        if (ReferenceSeedingRunner.IsDocumentGenerator(Assembly.GetEntryAssembly()?.GetName().Name))
        {
            return app;
        }

        app.ValidateIdentityModule();
        app.Services.ValidateNotificationsModule();
        return app;
    }
}
