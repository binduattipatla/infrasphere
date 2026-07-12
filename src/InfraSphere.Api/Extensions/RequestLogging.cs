using System.Security.Claims;
using InfraSphere.Api.Common;
using InfraSphere.Application.Common;
using Microsoft.AspNetCore.Diagnostics;
using Serilog;
using Serilog.Events;

namespace InfraSphere.Api.Extensions;

/// <summary>
/// The pieces of request logging and status-code handling that <c>Program.cs</c> wires in.
/// </summary>
public static class RequestLogging
{
    /// <summary>
    /// Adds who and where to the request summary line. Runs as the request completes, by
    /// which point authentication has identified the user.
    /// </summary>
    /// <remarks>
    /// Never the body, the query string or a header value other than the user agent:
    /// requests to this API carry passwords and tokens, and a log is the last place either
    /// should end up.
    /// </remarks>
    public static void Enrich(IDiagnosticContext diagnosticContext, HttpContext httpContext)
    {
        diagnosticContext.Set("ClientIp", httpContext.Connection.RemoteIpAddress?.ToString());
        diagnosticContext.Set("UserAgent", httpContext.Request.Headers.UserAgent.ToString());

        var userId = httpContext.User.FindFirstValue(InfraSphereClaims.Subject);
        if (!string.IsNullOrEmpty(userId))
        {
            diagnosticContext.Set("UserId", userId);
        }
    }

    /// <summary>
    /// A fault is an error and a refused request is a warning. Health probes arrive every
    /// few seconds and would bury everything else, so they are logged only when verbose.
    /// </summary>
    public static LogEventLevel LevelFor(HttpContext httpContext, double elapsedMs, Exception? exception)
    {
        if (exception is not null || httpContext.Response.StatusCode >= StatusCodes.Status500InternalServerError)
        {
            return LogEventLevel.Error;
        }

        if (httpContext.Request.Path.StartsWithSegments("/health"))
        {
            return LogEventLevel.Verbose;
        }

        return httpContext.Response.StatusCode >= StatusCodes.Status400BadRequest
            ? LogEventLevel.Warning
            : LogEventLevel.Information;
    }

    /// <summary>
    /// Writes the standard error document for a response the framework left without a body.
    /// </summary>
    public static Task WriteStatusCodeProblemAsync(StatusCodeContext statusCodeContext)
    {
        var context = statusCodeContext.HttpContext;
        var statusCode = context.Response.StatusCode;

        var (code, detail) = statusCode switch
        {
            StatusCodes.Status401Unauthorized =>
                (ErrorCodes.Unauthenticated, "Sign in to continue. Your session may have expired."),
            StatusCodes.Status403Forbidden =>
                (ErrorCodes.PermissionDenied, "Your account does not have the permission this action needs."),
            StatusCodes.Status404NotFound =>
                (ErrorCodes.RouteNotFound, "There is nothing at that address."),
            StatusCodes.Status405MethodNotAllowed =>
                (ErrorCodes.MethodNotAllowed, "That HTTP method is not supported here."),
            StatusCodes.Status415UnsupportedMediaType =>
                (ErrorCodes.UnsupportedMediaType, "Send the request body as application/json."),
            _ => (ErrorCodes.RequestFailed, (string?)null)
        };

        return ApiProblem.WriteAsync(context, ApiProblem.Create(context, statusCode, code, detail));
    }
}
