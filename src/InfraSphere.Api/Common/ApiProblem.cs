using System.Text.Json;
using Microsoft.AspNetCore.Mvc;

namespace InfraSphere.Api.Common;

/// <summary>
/// Builds and writes the one error document the API returns.
/// </summary>
/// <remarks>
/// Every failure — a service returning a failed <c>Result</c>, a model-binding error, a
/// 401 from the bearer handler, an unhandled exception — goes through here, so the shape
/// cannot drift between them. The contract is documented in <c>docs/api-standards.md</c>.
/// </remarks>
public static class ApiProblem
{
    public const string ContentType = "application/problem+json";

    /// <summary>The key used for an error that belongs to the request body as a whole.</summary>
    public const string BodyKey = "body";

    public static ProblemDetails Create(
        HttpContext context,
        int statusCode,
        string code,
        string? detail = null,
        IReadOnlyDictionary<string, string[]>? errors = null)
    {
        var problem = new ProblemDetails
        {
            Status = statusCode,
            Title = TitleFor(statusCode),
            Detail = detail,
            Instance = context.Request.Path
        };

        // The stable code clients switch on. Detail is prose and may be reworded.
        problem.Extensions["code"] = code;

        // The same value as the X-Correlation-ID response header and the CorrelationId
        // property on every log line the request produced.
        problem.Extensions["traceId"] = context.TraceIdentifier;

        if (errors is { Count: > 0 })
        {
            problem.Extensions["errors"] = NormalizeErrors(errors);
        }

        return problem;
    }

    public static Task WriteAsync(HttpContext context, ProblemDetails problem)
    {
        context.Response.StatusCode = problem.Status ?? StatusCodes.Status500InternalServerError;

        return context.Response.WriteAsJsonAsync(
            problem,
            options: (JsonSerializerOptions?)null,
            contentType: ContentType,
            cancellationToken: context.RequestAborted);
    }

    public static string TitleFor(int statusCode) => statusCode switch
    {
        StatusCodes.Status400BadRequest => "The request could not be processed.",
        StatusCodes.Status401Unauthorized => "Authentication is required.",
        StatusCodes.Status403Forbidden => "You do not have permission to do that.",
        StatusCodes.Status404NotFound => "The requested resource was not found.",
        StatusCodes.Status405MethodNotAllowed => "That method is not allowed on this resource.",
        StatusCodes.Status409Conflict => "The request conflicts with the current state.",
        StatusCodes.Status413PayloadTooLarge => "The request is too large.",
        StatusCodes.Status415UnsupportedMediaType => "That content type is not supported.",
        StatusCodes.Status503ServiceUnavailable => "A dependency is unavailable.",
        StatusCodes.Status504GatewayTimeout => "The request timed out.",
        >= 500 => "An unexpected error occurred.",
        _ => "The request could not be completed."
    };

    /// <summary>
    /// Re-keys field errors to the name the client sent.
    /// </summary>
    /// <remarks>
    /// The keys arrive in three dialects: C# property names from validation attributes and
    /// services (<c>Password</c>), JSON paths from the deserialiser (<c>$.password</c>),
    /// and an empty key for a body that could not be read at all. Clients send camelCase,
    /// so that is what they get back.
    /// </remarks>
    public static IReadOnlyDictionary<string, string[]> NormalizeErrors(IReadOnlyDictionary<string, string[]> errors)
    {
        var normalized = new Dictionary<string, string[]>(errors.Count, StringComparer.Ordinal);

        foreach (var (key, messages) in errors)
        {
            var name = NormalizeKey(key);

            normalized[name] = normalized.TryGetValue(name, out var existing)
                ? existing.Concat(messages).Distinct(StringComparer.Ordinal).ToArray()
                : messages;
        }

        return normalized;
    }

    public static string NormalizeKey(string key)
    {
        var trimmed = key.Trim();

        if (trimmed.StartsWith("$.", StringComparison.Ordinal))
        {
            trimmed = trimmed[2..];
        }

        if (trimmed.Length == 0 || trimmed == "$")
        {
            return BodyKey;
        }

        // Lower-case the first letter of every dotted segment: "Address.PostalCode"
        // becomes "address.postalCode", and "Roles[0]" becomes "roles[0]".
        var segments = trimmed.Split('.');
        for (var i = 0; i < segments.Length; i++)
        {
            var segment = segments[i];
            if (segment.Length > 0 && char.IsUpper(segment[0]))
            {
                segments[i] = char.ToLowerInvariant(segment[0]) + segment[1..];
            }
        }

        return string.Join('.', segments);
    }
}

/// <summary>
/// An action result that writes a problem document through <see cref="ApiProblem"/>.
/// </summary>
/// <remarks>
/// Deliberately not an <c>ObjectResult</c>: the controllers carry
/// <c>[Produces("application/json")]</c>, which rewrites an ObjectResult's content type
/// and would label an error as plain JSON. Writing it directly keeps every error on
/// <c>application/problem+json</c>, whichever part of the pipeline produced it.
/// </remarks>
public sealed class ApiProblemResult : IActionResult, Microsoft.AspNetCore.Mvc.Infrastructure.IStatusCodeActionResult
{
    public ApiProblemResult(ProblemDetails problem) => Problem = problem;

    public ProblemDetails Problem { get; }

    public int? StatusCode => Problem.Status;

    public Task ExecuteResultAsync(ActionContext context) => ApiProblem.WriteAsync(context.HttpContext, Problem);
}
