using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Net.Http.Headers;
using ServiceDesk.SharedKernel.Http;
using KestrelServerOptions = Microsoft.AspNetCore.Server.Kestrel.Core.KestrelServerOptions;

namespace ServiceDesk.Host.Http;

/// <summary>
/// Cross-cutting HTTP behaviour (B-004): Problem Details, correlation ID, JSON conventions, caching,
/// request size limits and health checks (API_CONTRACTS §1.1, §1.3; ARCHITECTURE §3.5).
/// </summary>
public static class ServiceDeskHttpExtensions
{
    private const string _readyTag = "ready";

    public static IServiceCollection AddServiceDeskHttp(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.ConfigureHttpJsonOptions(o => ServiceDeskJson.Apply(o.SerializerOptions));

        // Registered before AddProblemDetails so it is chosen over the default writer.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IProblemDetailsWriter, ApiProblemDetailsWriter>());
        services.AddProblemDetails();

        // Server-wide 1 MB cap (Kestrel's default is ~30 MB); raised per request only for opted-in uploads.
        services.Configure<KestrelServerOptions>(o => o.Limits.MaxRequestBodySize = RequestBodyLimitMiddleware.DefaultLimitBytes);
        services.Configure<ExceptionHandlerOptions>(o =>
            o.StatusCodeSelector = ex => ex is BadHttpRequestException bad ? bad.StatusCode : StatusCodes.Status500InternalServerError);

        // The W3C trace ID is in the scope of every log line; a client can't supply it.
        services.Configure<LoggerFactoryOptions>(o =>
            o.ActivityTrackingOptions = ActivityTrackingOptions.TraceId | ActivityTrackingOptions.SpanId);
        services.AddSingleton<DistributedContextPropagator>(new Correlation.IgnoreInboundPropagator());

        services.AddTransient<IStartupFilter, PublicCachingGuard>();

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

        // Empty 4xx/5xx (unknown route, wrong method, 401/403 short-circuits, ...) become Problem Details.
        app.UseWhen(IsApi, api => api.UseStatusCodePages());

        // Explicit, so routing (and everything after it) is inside the handlers above.
        app.UseRouting();
        app.UseWhen(IsApi, api => api.UseMiddleware<RequestBodyLimitMiddleware>());

        // B-005 / B-012: UseAuthentication() and UseAuthorization() go here, after routing and the body limit.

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
                context.Response.Headers.CacheControl = CacheControlFor(context);
            }

            return Task.CompletedTask;
        });

        return next(context);
    }

    /// <summary>
    /// <c>no-store</c> unless the endpoint allows public caching and the response is safe to share: 2xx,
    /// GET/HEAD, anonymous caller, no <c>Set-Cookie</c>, and nothing upstream (e.g. antiforgery) asked for
    /// <c>no-store</c>/<c>private</c>. Runs at OnStarting, after auth and antiforgery have added their headers.
    /// </summary>
    private static string CacheControlFor(HttpContext context)
    {
        var request = context.Request;
        var response = context.Response;
        var existing = response.Headers.CacheControl.ToString();

        return response.StatusCode is >= 200 and < 300
            && (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method))
            && context.User.Identity?.IsAuthenticated != true
            && !response.Headers.ContainsKey(HeaderNames.SetCookie)
            && !existing.Contains("no-store", StringComparison.OrdinalIgnoreCase)
            && !existing.Contains("private", StringComparison.OrdinalIgnoreCase)
            && context.GetEndpoint()?.Metadata.GetMetadata<PublicCachingMetadata>() is { } caching
            ? $"public, max-age={(long)caching.MaxAge.TotalSeconds}"
            : "no-store";
    }
}
