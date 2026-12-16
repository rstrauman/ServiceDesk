using Microsoft.Net.Http.Headers;

namespace ServiceDesk.IntegrationTests.Http;

/// <summary>The cookies a response set, and how to send them back with the <c>X-XSRF-TOKEN</c> header like the SPA does.</summary>
internal sealed record XsrfTokens(IReadOnlyList<SetCookieHeaderValue> Cookies)
{
    public const string RequestCookieName = "XSRF-TOKEN";
    public const string CookieName = ".ServiceDesk.Antiforgery";
    public const string HeaderName = "X-XSRF-TOKEN";

    public string? RequestToken => Find(RequestCookieName)?.Value.ToString();

    public static XsrfTokens From(HttpResponseMessage response) =>
        new(response.Headers.TryGetValues(HeaderNames.SetCookie, out var values) ? [.. SetCookieHeaderValue.ParseList([.. values])] : []);

    /// <summary>GETs a safe <c>/api</c> path, which issues a token pair when the request carries none.</summary>
    public static async Task<XsrfTokens> FetchAsync(HttpMessageInvoker client, Uri baseAddress, CancellationToken ct)
    {
        using var probe = new HttpRequestMessage(HttpMethod.Get, new Uri(baseAddress, "/api/"));
        using var response = await client.SendAsync(probe, ct);
        return From(response);
    }

    public SetCookieHeaderValue? Find(string name) => Cookies.FirstOrDefault(c => c.Name.Equals(name, StringComparison.Ordinal));

    /// <summary>Sends every cookie back, and the XSRF token in the header (or <paramref name="header"/> instead).</summary>
    public void ApplyTo(HttpRequestMessage request, string? header = null)
    {
        request.Headers.Add(HeaderNames.Cookie, string.Join("; ", Cookies.Select(c => $"{c.Name}={c.Value}")));
        request.Headers.Add(HeaderName, header ?? RequestToken);
    }
}

/// <summary>Acts like Angular's XSRF interceptor: an unsafe request without the header first fetches a token pair.</summary>
internal sealed class XsrfHandler : DelegatingHandler
{
    public XsrfHandler()
    {
    }

    public XsrfHandler(HttpMessageHandler inner)
        : base(inner)
    {
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var method = request.Method;
        if (method != HttpMethod.Get && method != HttpMethod.Head && !request.Headers.Contains(XsrfTokens.HeaderName))
        {
            using var invoker = new HttpMessageInvoker(InnerHandler!, disposeHandler: false);
            var tokens = await XsrfTokens.FetchAsync(invoker, request.RequestUri!, cancellationToken);
            tokens.ApplyTo(request);
        }

        return await base.SendAsync(request, cancellationToken);
    }
}
