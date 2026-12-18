using System.Reflection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using ServiceDesk.Identity.Application;
using ServiceDesk.Identity.Contracts;
using ServiceDesk.Identity.Domain;
using ServiceDesk.Identity.Infrastructure;
using ServiceDesk.Identity.Infrastructure.Secrets;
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

        // D-049: checked right after Build() by ValidateIdentityModule, so a bad key stops startup before any request.
        services.TryAddSingleton(sp => AuditEmailHashKeySettings.Resolve(
            sp.GetRequiredService<IConfiguration>(),
            sp.GetRequiredService<IHostEnvironment>(),
            ConfigurationOrigins.DefaultUserSecretsRoot()));

        services.AddScoped<IIdentityQueries, IdentityQueries>();
        services.AddScoped<IAuthAuditWriter, AuthAuditWriter>();

        services.AddReferenceSeeder<RolesSeeder>();
        services.AddReferenceSeeder<FirstAdminSeeder>();
        return services;
    }

    /// <summary>
    /// Checks Identity's secrets right after <c>Build()</c>, before the host runs and whether or not seeding is on
    /// (the <c>ValidateLocalFileStorage</c> pattern). Throws, naming settings and sources but never values, when
    /// <list type="bullet">
    /// <item><c>Identity:AuditEmailHashKey</c> comes from a configuration file, is not base64 of at least 32 bytes,
    /// or is missing outside Development (D-049);</item>
    /// <item><c>Seeding:Admin:Password</c> is set in a configuration file such as <c>appsettings*.json</c> (D-047).</item>
    /// </list>
    /// Skipped for the build-time OpenAPI export, which runs without configuration.
    /// </summary>
    public static THost ValidateIdentityModule<THost>(this THost app)
        where THost : IHost
    {
        ArgumentNullException.ThrowIfNull(app);
        if (string.Equals(Assembly.GetEntryAssembly()?.GetName().Name, "GetDocument.Insider", StringComparison.Ordinal))
        {
            return app;
        }

        _ = app.Services.GetRequiredService<AuditEmailHashKey>();
        _ = FirstAdminSettings.Read(app.Services.GetRequiredService<IConfiguration>(), ConfigurationOrigins.DefaultUserSecretsRoot());
        return app;
    }

    /// <param name="api">The <c>/api</c> route group created by the Host.</param>
    public static IEndpointRouteBuilder MapIdentityEndpoints(this IEndpointRouteBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);
        return api;
    }
}
