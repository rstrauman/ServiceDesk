using Microsoft.AspNetCore.Builder;

namespace ServiceDesk.SharedKernel.Http;

/// <summary>
/// Endpoint opt-in for multipart uploads up to 51 MB (API_CONTRACTS §1.1, N-8). Applies only when the
/// request is <c>multipart/form-data</c>; every other <c>/api</c> request is capped at 1 MB.
/// </summary>
public sealed class UploadLimitMetadata
{
    public const long MaxBytes = 51 * 1024 * 1024;

    internal UploadLimitMetadata()
    {
    }
}

/// <summary>Endpoint opt-out of the default <c>Cache-Control: no-store</c> for successful responses (e.g. the public logo).</summary>
public sealed class PublicCachingMetadata(TimeSpan maxAge)
{
    public TimeSpan MaxAge { get; } = maxAge;
}

public static class EndpointHttpMetadataExtensions
{
    /// <summary>Allows a <c>multipart/form-data</c> body of up to <see cref="UploadLimitMetadata.MaxBytes"/>.</summary>
    public static TBuilder WithUploadLimit<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new UploadLimitMetadata());

    /// <summary>Sends <c>Cache-Control: public, max-age=…</c> on 2xx responses instead of <c>no-store</c>. Errors stay <c>no-store</c>.</summary>
    public static TBuilder AllowPublicCaching<TBuilder>(this TBuilder builder, TimeSpan maxAge)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maxAge, TimeSpan.Zero);
        return builder.WithMetadata(new PublicCachingMetadata(maxAge));
    }
}
