using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ServiceDesk.SharedKernel.Http;

/// <summary>
/// The one way module endpoints return an error (API_CONTRACTS §1.3). The Host completes
/// <c>type</c> and <c>traceId</c> when the response is written.
/// </summary>
/// <example><c>return ApiProblem.Create(ProblemCodes.InvalidTransition, "A ticket needs an assignee first.");</c></example>
public static class ApiProblem
{
    public static ProblemHttpResult Create(string code, string? detail = null, string? title = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        return TypedResults.Problem(
            detail: detail,
            statusCode: ProblemCodes.StatusFor(code),
            title: title ?? ProblemCodes.TitleFor(code),
            extensions: new Dictionary<string, object?> { ["code"] = code });
    }

    /// <param name="errors">Messages keyed by field path; the Host writes the keys in camelCase.</param>
    public static ValidationProblem Validation(IDictionary<string, string[]> errors, string? detail = null) =>
        TypedResults.ValidationProblem(
            errors,
            detail: detail,
            title: ProblemCodes.TitleFor(ProblemCodes.Validation),
            extensions: new Dictionary<string, object?> { ["code"] = ProblemCodes.Validation });
}
