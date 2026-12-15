using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ServiceDesk.Host.Http;

/// <summary>
/// Cross-cutting HTTP behaviour (B-004): Problem Details, correlation ID, JSON conventions, caching,
/// request size limits and health checks (API_CONTRACTS §1.1, §1.3; ARCHITECTURE §3.5).
/// </summary>
public static class ServiceDeskHttpExtensions
{
    public const long JsonBodyLimitBytes = 1024 * 1024;
    public const long MultipartBodyLimitBytes = 51 * 1024 * 1024;

    private const string _readyTag = "ready";

    public static IServiceCollection AddServiceDeskHttp(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.ConfigureHttpJsonOptions(o => ServiceDeskJson.Apply(o.SerializerOptions));

        // Registered before AddProblemDetails so it is chosen over the default writer.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IProblemDetailsWriter, ApiProblemDetailsWriter>());
        services.AddProblemDetails();
        services.Configure<ExceptionHandlerOptions>(o =>
            o.StatusCodeSelector = ex => ex is BadHttpRequestException bad ? bad.StatusCode : StatusCodes.Status500InternalServerError);

        // The W3C trace ID is in the scope of every log line; a client can't supply it.
        services.Configure<LoggerFactoryOptions>(o =>
            o.ActivityTrackingOptions = ActivityTrackingOptions.TraceId | ActivityTrackingOptions.SpanId);
        services.AddSingleton<DistributedContextPropagator>(new Correlation.IgnoreInboundPropagator());

        services.AddHealthChecks()
            .AddCheck<SqlServerHealthCheck>("sqlserver", HealthStatus.Unhealthy, [_readyTag], TimeSpan.FromSeconds(5));

        return services;
    }

    /// <summary>Adds the middleware and maps <c>/health/live</c> and <c>/health/ready</c>. Call before mapping endpoints.</summary>
    public static WebApplication UseServiceDeskHttp(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.Use(AddResponseHeaders);

        // Never the developer exception page: details go to the log, the client gets a generic 500.
        app.UseExceptionHandler();

        app.UseWhen(IsApi, api =>
        {
            api.UseStatusCodePages(); // Empty 4xx/5xx (unknown route, wrong method, ...) become Problem Details.
            api.Use(LimitRequestBody);
        });

        app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
        app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = r => r.Tags.Contains(_readyTag) });

        return app;
    }

    private static bool IsApi(HttpContext context) => context.Request.Path.StartsWithSegments("/api");

    private static Task AddResponseHeaders(HttpContext context, RequestDelegate next)
    {
        var correlationId = Correlation.IdFor(context);
        var isApi = IsApi(context);

        // OnStarting runs after the exception handler has cleared the response, so errors get the headers too.
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[Correlation.HeaderName] = correlationId;
            if (isApi)
            {
                context.Response.Headers.CacheControl = "no-store";
            }

            return Task.CompletedTask;
        });

        return next(context);
    }

    private static Task LimitRequestBody(HttpContext context, RequestDelegate next)
    {
        var isMultipart = context.Request.ContentType?.StartsWith("multipart/", StringComparison.OrdinalIgnoreCase) ?? false;
        var limit = isMultipart ? MultipartBodyLimitBytes : JsonBodyLimitBytes;

        if (context.Request.ContentLength > limit)
        {
            context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge; // Written as Problem Details by status code pages.
            return Task.CompletedTask;
        }

        // Chunked bodies: the server (Kestrel/IIS) enforces the limit while the body is read.
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } feature)
        {
            feature.MaxRequestBodySize = limit;
        }

        return next(context);
    }
}
