using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using ServiceDesk.Identity.Application;
using ServiceDesk.Identity.Contracts;
using ServiceDesk.Identity.Domain;
using ServiceDesk.Identity.Endpoints;
using ServiceDesk.Identity.Infrastructure;
using ServiceDesk.Identity.Infrastructure.Secrets;
using ServiceDesk.Identity.Infrastructure.Seeding;
using ServiceDesk.Identity.Infrastructure.Sessions;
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

        // ASP.NET Core Identity's user, role and sign-in managers on the module's context, with the SECURITY §2.2
        // policy. Each token kind has its own provider: email confirmation here (24 hours, D-054), password reset
        // with B-015 (1 hour). No passkeys: schema v1.
        services.AddIdentityCore<User>(CredentialPolicy.Configure)
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<IdentityDbContext>()
            .AddSignInManager<ServiceDeskSignInManager>()
            .AddPasswordValidator<MaximumLengthPasswordValidator>()
            .AddTokenProvider<EmailConfirmationTokenProvider>(CredentialPolicy.EmailConfirmationTokenProvider);

        // App:PublicBaseUrl, for the links in auth emails (B-014). Checked by ValidateIdentityModule after Build().
        // Factories, so building the container needs no host environment; only reading the options does.
        services.AddOptions<AppOptions>().BindConfiguration(AppOptions.SectionName);
        services.AddSingleton<IPostConfigureOptions<AppOptions>>(sp => new AppOptionsDefaults(sp.GetRequiredService<IHostEnvironment>()));
        services.AddSingleton<IValidateOptions<AppOptions>>(sp => new AppOptionsValidator(sp.GetRequiredService<IHostEnvironment>()));

        // The cookie session (SECURITY §1, §2.2). The Host calls UseAuthentication() at its slot in the pipeline.
        services.AddAuthentication(IdentityConstants.ApplicationScheme)
            .AddIdentityCookies(cookies => cookies.ApplicationCookie!
                .Configure(SessionCookie.Configure)
                .Configure<SessionTicketStore>((o, store) => o.SessionStore = store));

        // D-052: sessions live in identity.Sessions; the cookie carries only a random key.
        services.AddSingleton<SessionTicketStore>();
        services.AddScoped<IUserSessions, UserSessions>();
        services.AddOptions<IdentityJobOptions>().BindConfiguration(IdentityJobOptions.SectionName);
        services.AddSingleton<SessionCleanupJob>();
        if (!IsDocumentGenerator())
        {
            services.AddHostedService(sp => sp.GetRequiredService<SessionCleanupJob>());
        }
        services.AddScoped<IPreviousSession, PreviousSession>();
        services.Configure<SecurityStampValidatorOptions>(o =>
        {
            o.ValidationInterval = SessionPolicy.RevalidationInterval;
            o.OnRefreshingPrincipal = SessionPrincipal.KeepSessionId;
        });

        // D-050: the key ring that encrypts the session cookie (and antiforgery tokens) lives in identity.DataProtectionKeys.
        // The build-time OpenAPI export starts the app without a database, so it gets throwaway in-memory keys.
        var dataProtection = services.AddDataProtection().SetApplicationName(SessionPolicy.DataProtectionApplicationName);
        if (IsDocumentGenerator())
        {
            dataProtection.UseEphemeralDataProtectionProvider();
        }
        else
        {
            dataProtection.PersistKeysToDbContext<IdentityDbContext>();
        }

        // D-049: checked right after Build() by ValidateIdentityModule, so a bad key stops startup before any request.
        services.TryAddSingleton(sp => AuditEmailHashKeySettings.Resolve(
            sp.GetRequiredService<IConfiguration>(),
            sp.GetRequiredService<IHostEnvironment>(),
            ConfigurationOrigins.DefaultUserSecretsRoot()));

        services.AddScoped<IIdentityQueries, IdentityQueries>();
        services.AddScoped<IAuthAuditWriter, AuthAuditWriter>();
        services.AddScoped<IIdentityUnitOfWork, IdentityUnitOfWork>();
        services.AddSingleton<DummyPasswordHash>();
        services.AddScoped<LoginHandler>();
        services.AddScoped<LogoutHandler>();
        services.AddScoped<CurrentUserQuery>();
        services.AddSingleton<AccountEmails>();
        services.AddScoped<RegisterHandler>();
        services.AddScoped<VerifyEmailHandler>();
        services.AddScoped<ResendVerificationHandler>();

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
    /// <item><c>Seeding:Admin:Password</c> is set in a configuration file such as <c>appsettings*.json</c> (D-047);</item>
    /// <item><c>App:PublicBaseUrl</c> is not an absolute URL, or outside Development is missing or not <c>https</c>
    /// (B-014), with an <see cref="OptionsValidationException"/>.</item>
    /// </list>
    /// Skipped for the build-time OpenAPI export, which runs without configuration.
    /// </summary>
    public static THost ValidateIdentityModule<THost>(this THost app)
        where THost : IHost
    {
        ArgumentNullException.ThrowIfNull(app);
        if (IsDocumentGenerator())
        {
            return app;
        }

        _ = app.Services.GetRequiredService<AuditEmailHashKey>();
        _ = FirstAdminSettings.Read(app.Services.GetRequiredService<IConfiguration>(), ConfigurationOrigins.DefaultUserSecretsRoot());
        _ = app.Services.GetRequiredService<IOptions<AppOptions>>().Value;
        return app;
    }

    private static bool IsDocumentGenerator() =>
        string.Equals(Assembly.GetEntryAssembly()?.GetName().Name, "GetDocument.Insider", StringComparison.Ordinal);

    /// <summary>
    /// Identity's middleware, which the Host adds after routing and right before <c>UseAuthentication()</c>: a sign-in
    /// request's session cookie is set aside, so the sign-in starts a new session (B-012, session fixation). Every
    /// other request passes straight through.
    /// </summary>
    public static IApplicationBuilder UseIdentityModule(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return app.UseMiddleware<PreviousSessionMiddleware>();
    }

    /// <param name="api">The <c>/api</c> route group created by the Host.</param>
    public static IEndpointRouteBuilder MapIdentityEndpoints(this IEndpointRouteBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);
        return api.MapAuthEndpoints();
    }
}
