using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using ServiceDesk.SharedKernel.Http;

namespace ServiceDesk.Host.Http;

/// <summary>
/// Per-IP fixed-window policies (SECURITY §5, D-045), attached by endpoints with <c>RequireRateLimiting</c>.
/// Each is configurable under <c>RateLimiting:&lt;policy&gt;</c> with <c>PermitLimit</c> and <c>Window</c>.
/// <c>/health</c> is outside the limiter; <c>/health/ready</c> is cached instead.
/// </summary>
internal static class ServiceDeskRateLimiting
{
    public const string SectionName = "RateLimiting";

    private static readonly (string Policy, int PermitLimit, TimeSpan Window)[] _defaults =
    [
        (RateLimitPolicies.AuthLogin, 10, TimeSpan.FromMinutes(1)),
        (RateLimitPolicies.AuthEmail, 10, TimeSpan.FromMinutes(15)),
        (RateLimitPolicies.AuthToken, 20, TimeSpan.FromMinutes(15)),
    ];

    public static void Add(IServiceCollection services)
    {
        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.OnRejected = OnRejectedAsync;
        });

        services.AddOptions<RateLimiterOptions>().Configure<IConfiguration>((options, configuration) =>
        {
            foreach (var (policy, defaultLimit, defaultWindow) in _defaults)
            {
                var section = configuration.GetSection($"{SectionName}:{policy}");
                var permitLimit = section.GetValue("PermitLimit", defaultLimit);
                var window = section.GetValue("Window", defaultWindow);
                if (permitLimit <= 0 || window <= TimeSpan.Zero)
                {
                    throw new InvalidOperationException($"{SectionName}:{policy} needs a positive PermitLimit and Window.");
                }

                options.AddPolicy(policy, context => RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions { PermitLimit = permitLimit, Window = window, QueueLimit = 0 }));
            }
        });
    }

    private static async ValueTask OnRejectedAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        var retryAfter = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var wait) ? wait : TimeSpan.FromMinutes(1);
        context.HttpContext.Response.Headers.RetryAfter =
            Math.Max(1, (long)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);

        await ApiProblem.Create(ProblemCodes.RateLimited).ExecuteAsync(context.HttpContext);
    }
}
