using Microsoft.AspNetCore.Http.Features;
using Microsoft.Net.Http.Headers;
using ServiceDesk.SharedKernel.Http;

namespace ServiceDesk.Host.Http;

/// <summary>
/// <c>/api</c> request size limits (API_CONTRACTS §1.1): 1 MB by default; up to 51 MB only for endpoints
/// that opt in with <see cref="EndpointHttpMetadataExtensions.WithUploadLimit{TBuilder}"/> and only for
/// <c>multipart/form-data</c>. Runs after routing so the endpoint's metadata is known.
/// </summary>
internal sealed class RequestBodyLimitMiddleware(RequestDelegate next, ILogger<RequestBodyLimitMiddleware> logger)
{
    public const long DefaultLimitBytes = 1024 * 1024;

    private static readonly Action<ILogger, Exception?> _featureUnavailable = LoggerMessage.Define(
        LogLevel.Warning,
        new EventId(1, "RequestBodyLimitUnavailable"),
        "The server does not let the request body limit be set per request; only Content-Length is checked.");

    private int _warned;

    public Task InvokeAsync(HttpContext context)
    {
        var limit = LimitFor(context);

        if (context.Request.ContentLength > limit)
        {
            context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge; // Written as Problem Details by status code pages.
            return Task.CompletedTask;
        }

        // Bodies without Content-Length (chunked): the server enforces the limit while the body is read.
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } feature)
        {
            feature.MaxRequestBodySize = limit;
        }
        else if (Interlocked.Exchange(ref _warned, 1) == 0)
        {
            _featureUnavailable(logger, null);
        }

        return next(context);
    }

    private static long LimitFor(HttpContext context)
    {
        var optedIn = context.GetEndpoint()?.Metadata.GetMetadata<UploadLimitMetadata>() is not null;
        var isFormData = MediaTypeHeaderValue.TryParse(context.Request.ContentType, out var mediaType)
            && mediaType.MediaType.Equals("multipart/form-data", StringComparison.OrdinalIgnoreCase);

        return optedIn && isFormData ? UploadLimitMetadata.MaxBytes : DefaultLimitBytes;
    }
}
