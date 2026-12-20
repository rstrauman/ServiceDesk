using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ServiceDesk.Identity.Application;

/// <summary>
/// Configuration section <c>App</c>: where users reach the SPA, for the links in auth emails (B-014).
/// <para>
/// <c>App:PublicBaseUrl</c> is required outside Development and must be an absolute <c>https</c> URL; Development
/// defaults to <see cref="DevelopmentPublicBaseUrl"/> (the Angular dev server) and also allows <c>http</c>. Checked
/// right after <c>Build()</c> by <c>ValidateIdentityModule</c>, so a bad value stops startup.
/// </para>
/// </summary>
internal sealed class AppOptions
{
    public const string SectionName = "App";
    public const string PublicBaseUrlKey = SectionName + ":PublicBaseUrl";
    public const string DevelopmentPublicBaseUrl = "http://localhost:4200";

    /// <summary>E.g. <c>https://servicedesk.example.com</c>; a path is allowed (a trailing slash is ignored).</summary>
    public string? PublicBaseUrl { get; set; }

    /// <summary>The validated base URL without a trailing slash, for building links.</summary>
    public string BaseUrl() =>
        PublicBaseUrl?.Trim().TrimEnd('/') is { Length: > 0 } url
            ? url
            : throw new InvalidOperationException($"{PublicBaseUrlKey} is not set.");

    /// <summary>A link to an SPA route, e.g. <c>Link("login")</c>.</summary>
    public string Link(string relativePath) => $"{BaseUrl()}/{relativePath.TrimStart('/')}";
}

/// <summary>The Development default for <see cref="AppOptions.PublicBaseUrl"/>.</summary>
internal sealed class AppOptionsDefaults(IHostEnvironment environment) : IPostConfigureOptions<AppOptions>
{
    public void PostConfigure(string? name, AppOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (environment.IsDevelopment() && string.IsNullOrWhiteSpace(options.PublicBaseUrl))
        {
            options.PublicBaseUrl = AppOptions.DevelopmentPublicBaseUrl;
        }
    }
}

/// <summary>
/// Validates <see cref="AppOptions"/>. The URL must be absolute with a host and no user info, query or fragment;
/// outside Development it must be <c>https</c>. Messages name the setting and the environment, not the value.
/// </summary>
internal sealed class AppOptionsValidator(IHostEnvironment environment) : IValidateOptions<AppOptions>
{
    public ValidateOptionsResult Validate(string? name, AppOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var value = options.PublicBaseUrl?.Trim();
        if (string.IsNullOrEmpty(value))
        {
            return ValidateOptionsResult.Fail(
                $"{AppOptions.PublicBaseUrlKey} is not set (environment: {environment.EnvironmentName}). "
                + "It is required outside Development: the absolute https URL users open the app at (B-014).");
        }

        var schemeAllowed = environment.IsDevelopment()
            ? (string[])[Uri.UriSchemeHttps, Uri.UriSchemeHttp]
            : [Uri.UriSchemeHttps];
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || !schemeAllowed.Contains(uri.Scheme, StringComparer.Ordinal)
            || string.IsNullOrEmpty(uri.Host)
            || uri.UserInfo.Length > 0
            || uri.Query.Length > 0
            || uri.Fragment.Length > 0)
        {
            return ValidateOptionsResult.Fail(
                $"{AppOptions.PublicBaseUrlKey} must be an absolute {string.Join(" or ", schemeAllowed)} URL without user info, "
                + $"query or fragment (environment: {environment.EnvironmentName}, B-014).");
        }

        return ValidateOptionsResult.Success;
    }
}
