using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace ServiceDesk.IntegrationTests.Http;

/// <summary>
/// API_CONTRACTS §1.2: there is no fallback authorization policy, so every API endpoint must say what it needs. An
/// endpoint mapped without either would be open to anyone by accident.
/// </summary>
public sealed class EndpointAuthorizationTests(ServiceDeskFactory factory) : IClassFixture<ServiceDeskFactory>
{
    private const string _unknownApiPathFallback = "/api/{**path}";

    [Fact]
    public void B012_every_api_endpoint_requires_authorization_or_is_explicitly_anonymous()
    {
        using var client = factory.CreateClient();
        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText is { } route && route.TrimStart('/').StartsWith("api", StringComparison.OrdinalIgnoreCase))
            .ToList();

        // The one exception: the unknown-path fallback, which only ever answers 404 and runs no code. It is left
        // undeclared on purpose, so a fallback policy covers it (AnonymousShellTests relies on that).
        var undeclared = endpoints
            .Where(e => e.RoutePattern.RawText != _unknownApiPathFallback)
            .Where(e => e.Metadata.GetMetadata<IAuthorizeData>() is null && e.Metadata.GetMetadata<IAllowAnonymous>() is null)
            .Select(e => $"{e.DisplayName} ({e.RoutePattern.RawText})")
            .ToList();

        Assert.True(undeclared.Count == 0, "API endpoints without RequireAuthorization or AllowAnonymous: " + string.Join(", ", undeclared));

        // The walk sees the real endpoints: sign-in (anonymous) and the current user (a session).
        Assert.Contains(endpoints, e => e.RoutePattern.RawText == "/api/auth/login" && e.Metadata.GetMetadata<IAllowAnonymous>() is not null);
        Assert.Contains(endpoints, e => e.RoutePattern.RawText == "/api/auth/me" && e.Metadata.GetMetadata<IAuthorizeData>() is not null);
    }
}
