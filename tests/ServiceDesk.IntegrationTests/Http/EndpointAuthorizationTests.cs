using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace ServiceDesk.IntegrationTests.Http;

/// <summary>
/// API_CONTRACTS §1.2: there is no fallback authorization policy, so every API endpoint must say what it needs. An
/// endpoint mapped without either would be open to anyone by accident; one with both is anonymous, whatever its
/// RequireAuthorization says.
/// </summary>
public sealed class EndpointAuthorizationTests(ServiceDeskFactory factory) : IClassFixture<ServiceDeskFactory>
{
    private const string _unknownApiPathFallback = "/api/{**path}";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task B012_every_api_endpoint_either_requires_authorization_or_is_explicitly_anonymous()
    {
        using var client = factory.CreateClient();
        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText is { } route && route.TrimStart('/').StartsWith("api", StringComparison.OrdinalIgnoreCase))
            .ToList();

        // The one exception: the unknown-path fallback, which only answers 404. It is left undeclared on purpose, so a
        // fallback policy would cover it (AnonymousShellTests relies on that). Exempt only if it really is that.
        var fallback = Assert.Single(endpoints, e => e.RoutePattern.RawText == _unknownApiPathFallback);
        Assert.Equal(int.MaxValue, fallback.Order);
        Assert.StartsWith("Fallback", fallback.DisplayName, StringComparison.Ordinal);
        Assert.Null(fallback.Metadata.GetMetadata<IAuthorizeData>());
        Assert.Null(fallback.Metadata.GetMetadata<IAllowAnonymous>());
        using (var unknown = await client.GetAsync(new Uri("/api/no-such-endpoint", UriKind.Relative), Ct))
        {
            await ProblemAssert.IsProblemAsync(unknown, HttpStatusCode.NotFound, "not-found");
        }

        var declared = endpoints.Where(e => !ReferenceEquals(e, fallback)).ToList();
        var undeclared = declared
            .Where(e => e.Metadata.GetMetadata<IAuthorizeData>() is null && e.Metadata.GetMetadata<IAllowAnonymous>() is null)
            .Select(Describe)
            .ToList();
        var both = declared
            .Where(e => e.Metadata.GetMetadata<IAuthorizeData>() is not null && e.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            .Select(Describe)
            .ToList();

        Assert.True(undeclared.Count == 0, "API endpoints without RequireAuthorization or AllowAnonymous: " + string.Join(", ", undeclared));
        Assert.True(both.Count == 0, "API endpoints with both RequireAuthorization and AllowAnonymous: " + string.Join(", ", both));

        // The walk sees the real endpoints: sign-in (anonymous) and the current user (a session).
        Assert.Contains(declared, e => e.RoutePattern.RawText == "/api/auth/login" && e.Metadata.GetMetadata<IAllowAnonymous>() is not null);
        Assert.Contains(declared, e => e.RoutePattern.RawText == "/api/auth/me" && e.Metadata.GetMetadata<IAuthorizeData>() is not null);
    }

    private static string Describe(RouteEndpoint endpoint) => $"{endpoint.DisplayName} ({endpoint.RoutePattern.RawText})";
}
