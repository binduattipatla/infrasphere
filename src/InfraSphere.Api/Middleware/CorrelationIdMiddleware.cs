using System.Security.Claims;
using InfraSphere.Application.Common;
using Serilog.Context;

namespace InfraSphere.Api.Middleware;

/// <summary>
/// Gives every request one id that appears in the response, the error body and every log
/// line the request produces.
/// </summary>
/// <remarks>
/// A caller may supply its own in <c>X-Correlation-ID</c>, which is how one user action is
/// followed across the frontend, a gateway and this API. Otherwise one is generated. The
/// value replaces <see cref="HttpContext.TraceIdentifier"/>, so the <c>traceId</c> in an
/// error document and the header are always the same thing — a support ticket quoting
/// either can be found in the logs with a single search.
/// </remarks>
public sealed class CorrelationIdMiddleware
{
    public const string HeaderName = "X-Correlation-ID";

    private const int MaxLength = 64;

    private readonly RequestDelegate _next;

    public CorrelationIdMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = Resolve(context.Request.Headers[HeaderName].ToString());

        context.TraceIdentifier = correlationId;

        // Set as the response starts rather than now: the exception middleware clears the
        // response before writing an error, and the header has to survive that.
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = correlationId;
            return Task.CompletedTask;
        });

        using (LogContext.PushProperty("CorrelationId", correlationId))
        {
            await _next(context);
        }
    }

    /// <summary>
    /// Accepts a supplied id only if it is short and plain. The value is written to the
    /// log and echoed in a header, so anything else — a newline, a megabyte of text — is
    /// an injection attempt and is replaced rather than repeated.
    /// </summary>
    internal static string Resolve(string? supplied)
    {
        if (!string.IsNullOrEmpty(supplied) && supplied.Length <= MaxLength && supplied.All(IsSafe))
        {
            return supplied;
        }

        return Guid.NewGuid().ToString("N");
    }

    private static bool IsSafe(char c) => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.';
}

/// <summary>
/// Adds the signed-in user to the log context for the rest of the request.
/// </summary>
/// <remarks>
/// Runs after authentication, which is the first point the user is known. Only the id is
/// recorded: it identifies the account without putting an email address in every log line.
/// </remarks>
public sealed class UserLogContextMiddleware
{
    private readonly RequestDelegate _next;

    public UserLogContextMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        var userId = context.User.FindFirstValue(InfraSphereClaims.Subject);

        if (string.IsNullOrEmpty(userId))
        {
            await _next(context);
            return;
        }

        using (LogContext.PushProperty("UserId", userId))
        {
            await _next(context);
        }
    }
}

public static class LoggingMiddlewareExtensions
{
    public static IApplicationBuilder UseCorrelationId(this IApplicationBuilder app) =>
        app.UseMiddleware<CorrelationIdMiddleware>();

    public static IApplicationBuilder UseUserLogContext(this IApplicationBuilder app) =>
        app.UseMiddleware<UserLogContextMiddleware>();
}
