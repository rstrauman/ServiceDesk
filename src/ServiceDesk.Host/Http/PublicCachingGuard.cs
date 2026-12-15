using Microsoft.AspNetCore.Authorization;
using ServiceDesk.SharedKernel.Http;

namespace ServiceDesk.Host.Http;

/// <summary>
/// Fails startup if an endpoint allows public caching but requires authorization: a shared cache must
/// never store a response meant for a signed-in user.
/// </summary>
internal sealed class PublicCachingGuard : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        next(app); // Maps the endpoints (UseEndpoints) so the data source below is complete.
        Validate(app.ApplicationServices.GetRequiredService<EndpointDataSource>().Endpoints);
    };

    public static void Validate(IEnumerable<Endpoint> endpoints)
    {
        var offenders = endpoints
            .Where(e => e.Metadata.GetMetadata<PublicCachingMetadata>() is not null
                && e.Metadata.GetMetadata<IAuthorizeData>() is not null
                && e.Metadata.GetMetadata<IAllowAnonymous>() is null)
            .Select(e => e.DisplayName)
            .ToList();

        if (offenders.Count > 0)
        {
            throw new InvalidOperationException(
                $"AllowPublicCaching is only for anonymous endpoints, but these require authorization: {string.Join(", ", offenders)}");
        }
    }
}
