namespace ServiceDesk.SharedKernel.Http;

/// <summary>
/// The stable, machine-readable <c>code</c> values of API Problem Details (API_CONTRACTS §1.3),
/// with the HTTP status and default title that belong to each.
/// </summary>
public static class ProblemCodes
{
    public const string Validation = "validation";
    public const string AntiforgeryFailed = "antiforgery-failed";
    public const string Unauthenticated = "unauthenticated";

    /// <summary>Every failed sign-in, whatever the reason (API_CONTRACTS §2: no enumeration).</summary>
    public const string InvalidCredentials = "invalid-credentials";

    /// <summary>
    /// An emailed one-time token (verification, reset) is unknown, malformed, expired or not for this user: one answer
    /// for every reason (API_CONTRACTS §2).
    /// </summary>
    public const string InvalidToken = "invalid-token";
    public const string Forbidden = "forbidden";
    public const string NotFound = "not-found";
    public const string MethodNotAllowed = "method-not-allowed";
    public const string ConcurrencyConflict = "concurrency-conflict";
    public const string InvalidTransition = "invalid-transition";
    public const string Conflict = "conflict";
    public const string PayloadTooLarge = "payload-too-large";
    public const string UnsupportedMediaType = "unsupported-media-type";
    public const string RateLimited = "rate-limited";
    public const string ServerError = "server-error";

    /// <summary>Fallback for 4xx statuses that API_CONTRACTS §1.3 gives no code (e.g. 406, 431).</summary>
    public const string BadRequest = "bad-request";

    private static readonly Dictionary<string, (int Status, string Title)> _known = new(StringComparer.Ordinal)
    {
        [Validation] = (400, "One or more fields are invalid."),
        [AntiforgeryFailed] = (400, "The request could not be verified. Refresh the page and try again."),
        [Unauthenticated] = (401, "You need to sign in."),
        [InvalidCredentials] = (401, "The email or password is incorrect."),
        [InvalidToken] = (400, "This link is invalid or has expired."),
        [Forbidden] = (403, "You are not allowed to do this."),
        [NotFound] = (404, "The resource was not found."),
        [MethodNotAllowed] = (405, "This method is not allowed for this resource."),
        [ConcurrencyConflict] = (409, "Someone else changed this item. Refresh and try again."),
        [InvalidTransition] = (409, "This status change is not allowed."),
        [Conflict] = (409, "This conflicts with an existing item."),
        [PayloadTooLarge] = (413, "The request is too large."),
        [UnsupportedMediaType] = (415, "This file type is not supported."),
        [RateLimited] = (429, "Too many requests. Try again later."),
        [ServerError] = (500, "An unexpected error occurred."),
        [BadRequest] = (400, "The request is not valid."),
    };

    private static readonly Dictionary<int, string> _byStatus = new()
    {
        [400] = Validation,
        [401] = Unauthenticated,
        [403] = Forbidden,
        [404] = NotFound,
        [405] = MethodNotAllowed,
        [409] = Conflict,
        [413] = PayloadTooLarge,
        [415] = UnsupportedMediaType,
        [429] = RateLimited,
    };

    /// <summary>The HTTP status for a known code; 500 for an unknown one.</summary>
    public static int StatusFor(string code) => _known.TryGetValue(code, out var known) ? known.Status : 500;

    /// <summary>The default human-readable title for a code.</summary>
    public static string TitleFor(string code) =>
        _known.TryGetValue(code, out var known) ? known.Title : _known[ServerError].Title;

    /// <summary>The code used when an error carries only a status (e.g. unknown route, wrong method).</summary>
    public static string ForStatus(int status) =>
        status >= 500 ? ServerError : _byStatus.GetValueOrDefault(status, BadRequest);
}
