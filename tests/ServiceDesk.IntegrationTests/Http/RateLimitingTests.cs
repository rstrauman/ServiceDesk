using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ServiceDesk.SharedKernel.Http;

namespace ServiceDesk.IntegrationTests.Http;

/// <summary>B-005 AC 4 (SECURITY §5, D-045): named per-IP policies, 429 rate-limited with Retry-After.</summary>
public sealed class RateLimitingTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(RateLimitPolicies.AuthLogin, 10, 60)]
    [InlineData(RateLimitPolicies.AuthEmail, 10, 15 * 60)]
    [InlineData(RateLimitPolicies.AuthToken, 20, 15 * 60)]
    public async Task B005_policy_allows_its_limit_then_returns_429_with_retry_after(string policy, int limit, int windowSeconds)
    {
        await using var host = await StartAsync();

        for (var i = 0; i < limit; i++)
        {
            using var allowed = await host.Client.PostAsync(new Uri($"/api/test/limited/{policy}", UriKind.Relative), null, Ct);
            Assert.Equal(HttpStatusCode.NoContent, allowed.StatusCode);
        }

        using var rejected = await host.Client.PostAsync(new Uri($"/api/test/limited/{policy}", UriKind.Relative), null, Ct);

        await ProblemAssert.IsProblemAsync(rejected, HttpStatusCode.TooManyRequests, "rate-limited");
        ProblemAssert.HasNoStore(rejected);
        SecurityHeadersAssert.Present(rejected);
        var retryAfter = rejected.Headers.RetryAfter?.Delta;
        Assert.NotNull(retryAfter);
        Assert.InRange(retryAfter.Value.TotalSeconds, 1, windowSeconds);
    }

    [Fact]
    public async Task B005_policies_count_separately()
    {
        await using var host = await StartAsync();
        await ExhaustAsync(host, RateLimitPolicies.AuthLogin, 10);

        using var other = await host.Client.PostAsync(new Uri($"/api/test/limited/{RateLimitPolicies.AuthToken}", UriKind.Relative), null, Ct);

        Assert.Equal(HttpStatusCode.NoContent, other.StatusCode);
    }

    [Fact]
    public async Task B005_policies_are_partitioned_by_client_ip()
    {
        await using var host = await StartAsync();
        var server = (TestServer)host.Services.GetRequiredService<IServer>();

        for (var i = 0; i < 10; i++)
        {
            Assert.Equal(StatusCodes.Status204NoContent, await GetFromAsync(server, "10.0.0.1"));
        }

        Assert.Equal(StatusCodes.Status429TooManyRequests, await GetFromAsync(server, "10.0.0.1"));
        Assert.Equal(StatusCodes.Status204NoContent, await GetFromAsync(server, "10.0.0.2"));
    }

    [Theory]
    [InlineData("2001:db8:1:2::1", "2001:db8:1:2:ffff:eeee:dddd:5", true)] // same /64
    [InlineData("::ffff:10.0.0.7", "10.0.0.7", true)] // IPv4-mapped equals its IPv4 form
    [InlineData("2001:db8:1:2::1", "2001:db8:1:3::1", false)] // different /64
    [InlineData("10.0.0.7", "10.0.0.8", false)]
    public async Task B005_ipv6_clients_are_partitioned_by_64_prefix(string first, string second, bool shareBudget)
    {
        await using var host = await StartAsync();
        var server = (TestServer)host.Services.GetRequiredService<IServer>();

        for (var i = 0; i < 10; i++)
        {
            Assert.Equal(StatusCodes.Status204NoContent, await GetFromAsync(server, first));
        }

        var expected = shareBudget ? StatusCodes.Status429TooManyRequests : StatusCodes.Status204NoContent;
        Assert.Equal(expected, await GetFromAsync(server, second));
    }

    [Fact]
    public async Task B005_limits_are_configurable()
    {
        await using var host = await StartAsync(new Dictionary<string, string?>
        {
            [$"RateLimiting:{RateLimitPolicies.AuthLogin}:PermitLimit"] = "2",
            [$"RateLimiting:{RateLimitPolicies.AuthLogin}:Window"] = "00:00:30",
        });

        await ExhaustAsync(host, RateLimitPolicies.AuthLogin, 2);
        using var rejected = await host.Client.PostAsync(new Uri($"/api/test/limited/{RateLimitPolicies.AuthLogin}", UriKind.Relative), null, Ct);

        await ProblemAssert.IsProblemAsync(rejected, HttpStatusCode.TooManyRequests, "rate-limited");
        Assert.InRange(rejected.Headers.RetryAfter!.Delta!.Value.TotalSeconds, 1, 30);
    }

    [Fact]
    public async Task B005_endpoints_without_a_policy_are_not_limited()
    {
        await using var host = await StartAsync();

        for (var i = 0; i < 30; i++)
        {
            using var response = await host.Client.GetAsync(new Uri("/api/test/sample", UriKind.Relative), Ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }

    private static Task<TestApiHost> StartAsync(IReadOnlyDictionary<string, string?>? configuration = null) =>
        TestApiHost.StartAsync(configuration: configuration, mapExtra: api =>
        {
            foreach (var policy in new[] { RateLimitPolicies.AuthLogin, RateLimitPolicies.AuthEmail, RateLimitPolicies.AuthToken })
            {
                api.MapPost($"/limited/{policy}", () => TypedResults.NoContent()).RequireRateLimiting(policy);
            }

            api.MapGet("/limited-get", () => TypedResults.NoContent()).RequireRateLimiting(RateLimitPolicies.AuthLogin);
        });

    private static async Task ExhaustAsync(TestApiHost host, string policy, int limit)
    {
        for (var i = 0; i < limit; i++)
        {
            using var response = await host.Client.PostAsync(new Uri($"/api/test/limited/{policy}", UriKind.Relative), null, Ct);
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }
    }

    private static async Task<int> GetFromAsync(TestServer server, string ip)
    {
        var context = await server.SendAsync(c =>
        {
            c.Request.Method = HttpMethods.Get;
            c.Request.Path = "/api/test/limited-get";
            c.Connection.RemoteIpAddress = IPAddress.Parse(ip);
        });
        return context.Response.StatusCode;
    }
}
