using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Net.Http.Headers;
using ServiceDesk.SharedKernel.Http;
using KestrelServerOptions = Microsoft.AspNetCore.Server.Kestrel.Core.KestrelServerOptions;

namespace ServiceDesk.Host.Http;

/// <summary>
/// Cross-cutting HTTP behaviour (B-004, B-005): Problem Details, correlation ID, JSON conventions, caching,
/// request size limits, health checks, security headers, cookie policy, antiforgery and rate limiting
/// (API_CONTRACTS §1.1–§1.3; ARCHITECTURE §3.5; SECURITY §1, §5).
/// </summary>
public static class ServiceDeskHttpExtensions
{
    private const string _readyTag = "ready";
    private const string _sqlServerCheck = "sqlserver";

    internal static readonly TimeSpan ReadyCacheTtl = TimeSpan.FromSeconds(10);

    private static readonly Action<ILogger, int, Exception?> _badRequest = LoggerMessage.Define<int>(
        LogLevel.Information, new EventId(1, "BadHttpRequest"), "Bad request rejected with status {StatusCode}.");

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
        {
            o.StatusCodeSelector = ex => ex is BadHttpRequestException bad ? bad.StatusCode : StatusCodes.Status500InternalServerError;
            o.SuppressDiagnosticsCallback = SuppressBadRequestDiagnostics;
        });

        // The W3C trace ID is in the scope of every log line; a client can't supply it.
        services.Configure<LoggerFactoryOptions>(o =>
            o.ActivityTrackingOptions = ActivityTrackingOptions.TraceId | ActivityTrackingOptions.SpanId);
        services.AddSingleton<DistributedContextPropagator>(new Correlation.IgnoreInboundPropagator());

        services.AddTransient<IStartupFilter, PublicCachingGuard>();

        // SameSite=Strict and Secure on every cookie the app issues (D-022). HttpOnly is per cookie: XSRF-TOKEN is read by the SPA.
        services.Configure<CookiePolicyOptions>(o =>
        {
            o.MinimumSameSitePolicy = Microsoft.AspNetCore.Http.SameSiteMode.Strict;
            o.Secure = CookieSecurePolicy.Always;
        });
        services.AddAntiforgery(Xsrf.Configure);
        services.AddSingleton<IAntiforgeryTokenIssuer, AntiforgeryTokenIssuer>();
        ServiceDeskRateLimiting.Add(services);

        // Authentication services for UseAuthentication(); the Identity module adds the session cookie scheme (B-012).
        // Authorization policies go per endpoint group (API_CONTRACTS §1.2), never as a fallback policy.
        services.AddAuthentication();
        services.AddAuthorization();

        services.TryAddSingleton(TimeProvider.System);
        services.AddKeyedSingleton<IHealthCheck, SqlServerHealthCheck>(_sqlServerCheck);
        services.AddSingleton(sp => new CachedHealthCheck(
            sp.GetRequiredKeyedService<IHealthCheck>(_sqlServerCheck), sp.GetRequiredService<TimeProvider>(), ReadyCacheTtl));
        services.AddHealthChecks().Add(new HealthCheckRegistration(
            _sqlServerCheck, sp => sp.GetRequiredService<CachedHealthCheck>(), HealthStatus.Unhealthy, [_readyTag], TimeSpan.FromSeconds(5)));

        return services;
    }

    /// <summary>
    /// Adds the middleware, including static files (the SPA, always anonymous), and maps <c>/health/live</c> and
    /// <c>/health/ready</c>. Call before mapping endpoints. In Production, fails if the database certificate isn't validated.
    /// </summary>
    public static WebApplication UseServiceDeskHttp(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        if (!app.Environment.IsDevelopment())
        {
            ProductionDatabaseGuard.Validate(app.Configuration, app.Environment.EnvironmentName);
        }

        var sendHsts = !app.Environment.IsDevelopment();
        app.Use((context, next) => AddResponseHeaders(context, next, sendHsts));
        app.UseCookiePolicy();

        // Never the developer exception page: details go to the log, the client gets a generic 500.
        app.UseExceptionHandler();

        // Empty 4xx/5xx (unknown route, wrong method, 401/403 short-circuits, ...) become Problem Details.
        app.UseWhen(IsApi, api => api.UseStatusCodePages());

        // The built SPA (ARCHITECTURE §3.1). Before routing and authorization: static files never need a session.
        app.UseStaticFiles();

        // Explicit, so routing (and everything after it) is inside the handlers above.
        app.UseRouting();
        app.UseWhen(IsApi, api => api.UseMiddleware<RequestBodyLimitMiddleware>());

        // Module middleware that must see the request before authentication (B-012: a sign-in never continues the
        // session its request arrived with).
        app.UseServiceDeskModules();

        // Explicit, so authentication runs inside the exception handler and Problem Details (not at the top of the
        // pipeline, where WebApplication would otherwise add it), and before antiforgery: tokens are bound to the
        // user, who must be known first.
        app.UseAuthentication();
        app.UseWhen(IsApi, api => api.UseMiddleware<AntiforgeryMiddleware>());

        // Form-bound minimal API endpoints (IFormFile) carry antiforgery metadata and fail without the framework
        // middleware after routing. The check above has already rejected anything it would.
        app.UseAntiforgery();
        app.UseRateLimiter();

        // Policies are attached per endpoint group. No fallback policy: the SPA shell and health stay anonymous.
        app.UseAuthorization();

        // Probes never sign in. /health is outside the rate limiter; /health/ready is cached instead.
        app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
        app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = r => r.Tags.Contains(_readyTag) }).AllowAnonymous();

        return app;
    }

    private static bool IsApi(HttpContext context) => context.Request.Path.StartsWithSegments("/api");

    private static Task AddResponseHeaders(HttpContext context, RequestDelegate next, bool sendHsts)
    {
        var correlationId = Correlation.IdFor(context);
        var isApi = IsApi(context);

        // OnStarting runs after the exception handler has cleared the response, so errors get the headers too.
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[Correlation.HeaderName] = correlationId;
            SecurityHeaders.Apply(context, sendHsts);
            if (isApi)
            {
                context.Response.Headers.CacheControl = CacheControlFor(context);
            }

            return Task.CompletedTask;
        });

        return next(context);
    }

    /// <summary>
    /// Kestrel's <see cref="BadHttpRequestException"/> (e.g. a chunked body over the limit) is the client's fault:
    /// logged at Information instead of the exception handler's Error.
    /// </summary>
    private static bool SuppressBadRequestDiagnostics(ExceptionHandlerSuppressDiagnosticsContext context)
    {
        if (context.Exception is not BadHttpRequestException bad)
        {
            return false;
        }

        var logger = context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(ServiceDeskHttpExtensions));
        _badRequest(logger, bad.StatusCode, bad);
        return true;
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
