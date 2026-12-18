using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using ServiceDesk.Notifications.Application;
using ServiceDesk.Notifications.Contracts;
using ServiceDesk.Notifications.Infrastructure;
using ServiceDesk.SharedKernel.Persistence;

namespace ServiceDesk.Notifications;

/// <summary>Composition entry point for the Notifications module (ARCHITECTURE §2.3).</summary>
public static class NotificationsModule
{
    public static IServiceCollection AddNotificationsModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        // Notifications only consumes integration events, so its context has no outbox.
        services.AddModuleDbContext<NotificationsDbContext>(NotificationsDbContext.SchemaName, useOutbox: false);

        services.TryAddSingleton(TimeProvider.System);
        var email = services.AddOptions<EmailOptions>().Bind(configuration.GetSection(EmailOptions.SectionName));

        // The build-time OpenAPI export starts the host in Production without configuration; it sends no email.
        if (!EmailSender.IsDocumentGenerator())
        {
            email.ValidateOnStart();
        }

        services.AddSingleton<IValidateOptions<EmailOptions>, EmailOptionsValidator>();

        services.AddScoped<IEmailStore, EfEmailStore>();
        services.AddScoped<EmailQueue>();
        services.AddScoped<IAuthEmailSender>(sp => sp.GetRequiredService<EmailQueue>());
        services.AddSingleton<EmailSignal>();
        services.AddSingleton<IEmailTransport, MailKitEmailTransport>();

        services.AddSingleton<EmailSender>();
        services.AddHostedService(sp => sp.GetRequiredService<EmailSender>());
        services.AddSingleton<EmailRetentionJob>();
        services.AddHostedService(sp => sp.GetRequiredService<EmailRetentionJob>());
        return services;
    }

    /// <summary>
    /// Checks the module's settings, including the D-047 SMTP TLS guard (outside Development, <c>Email:Smtp:Security</c>
    /// must be <c>StartTls</c> or <c>SslOnConnect</c>). The Host calls it right after <c>Build()</c>, before the host
    /// runs, so an unsafe setting fails startup with an <see cref="OptionsValidationException"/> that names the
    /// setting only, never a secret.
    /// </summary>
    public static IServiceProvider ValidateNotificationsModule(this IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        _ = services.GetRequiredService<IOptions<EmailOptions>>().Value;
        return services;
    }

    /// <param name="api">The <c>/api</c> route group created by the Host.</param>
    public static IEndpointRouteBuilder MapNotificationsEndpoints(this IEndpointRouteBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);
        return api;
    }
}
