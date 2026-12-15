using System.Text.Json;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;
using ServiceDesk.SharedKernel.Http;
using ProblemDetails = Microsoft.AspNetCore.Mvc.ProblemDetails;

namespace ServiceDesk.Host.Http;

/// <summary>
/// Writes every Problem Details response (endpoint results, status code pages, unhandled exceptions)
/// in the API_CONTRACTS §1.3 shape: <c>type</c> /problems/&lt;code&gt;, <c>title</c>, <c>status</c>,
/// <c>code</c>, <c>traceId</c>. 5xx responses are reduced to a generic body so nothing leaks.
/// </summary>
internal sealed class ApiProblemDetailsWriter(IOptions<JsonOptions> jsonOptions) : IProblemDetailsWriter
{
    public bool CanWrite(ProblemDetailsContext context) => true;

    public ValueTask WriteAsync(ProblemDetailsContext context)
    {
        var http = context.HttpContext;
        var problem = Normalize(context.ProblemDetails, http.Response.StatusCode);
        problem.Extensions["traceId"] = Correlation.IdFor(http);
        http.Response.StatusCode = problem.Status!.Value;

        return new ValueTask(http.Response.WriteAsJsonAsync(
            problem, problem.GetType(), jsonOptions.Value.SerializerOptions, "application/problem+json"));
    }

    private static ProblemDetails Normalize(ProblemDetails problem, int responseStatus)
    {
        var status = problem.Status ?? responseStatus;
        if (status >= 500)
        {
            // Generic only: drop detail, instance, errors and any extension a caller may have added.
            problem = new ProblemDetails { Title = ProblemCodes.TitleFor(ProblemCodes.ServerError) };
            problem.Extensions["code"] = ProblemCodes.ServerError;
        }

        var code = problem.Extensions.TryGetValue("code", out var value) && value is string { Length: > 0 } given
            ? given
            : ProblemCodes.ForStatus(status);

        problem.Status = status;
        problem.Type = $"/problems/{code}";
        problem.Title ??= ProblemCodes.TitleFor(code);
        problem.Extensions["code"] = code;

        if (problem is HttpValidationProblemDetails validation)
        {
            validation.Errors = CamelCaseKeys(validation.Errors);
        }

        return problem;
    }

    /// <summary>Converts each segment of a field path to camelCase: <c>Attachments[1].FileName</c> → <c>attachments[1].fileName</c>.</summary>
    internal static Dictionary<string, string[]> CamelCaseKeys(IDictionary<string, string[]> errors)
    {
        var result = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var (key, messages) in errors)
        {
            var path = string.Join('.', key.Split('.').Select(JsonNamingPolicy.CamelCase.ConvertName));
            result[path] = result.TryGetValue(path, out var existing) ? [.. existing, .. messages] : messages;
        }

        return result;
    }
}
