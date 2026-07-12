using InfraSphere.Api.Common;
using InfraSphere.Application.Common;
using InfraSphere.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace InfraSphere.Api.Middleware;

/// <summary>
/// Turns an unhandled exception into a ProblemDetails response.
/// </summary>
/// <remarks>
/// Expected failures never reach here — services return <c>Result</c> for those. Anything
/// that does is a genuine fault, so the response says nothing about it beyond a trace id.
/// The detail goes to the log, where the trace id ties the two together; returning a stack
/// trace or a database message to the caller hands an attacker a map of the system.
/// </remarks>
public sealed class ExceptionHandlingMiddleware
{
    private const string GenericFaultDetail = "Something went wrong. Quote the trace id when reporting this.";

    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;
    private readonly IHostEnvironment _environment;

    public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger, IHostEnvironment environment)
    {
        _next = next;
        _logger = logger;
        _environment = environment;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // The client hung up. Not an error, and there is nobody left to respond to.
            _logger.LogDebug("Request {Path} was cancelled by the client.", context.Request.Path);
        }
        catch (Exception ex)
        {
            await HandleAsync(context, ex);
        }
    }

    private async Task HandleAsync(HttpContext context, Exception exception)
    {
        var fault = Classify(exception);

        // A 4xx here is the caller's doing — a lost race, a malformed request — and is
        // worth a warning. Only a 5xx is the platform failing and worth waking someone for.
        var level = fault.StatusCode >= StatusCodes.Status500InternalServerError ? LogLevel.Error : LogLevel.Warning;

        _logger.Log(
            level,
            exception,
            "Unhandled exception on {Method} {Path} mapped to {StatusCode} {ErrorCode}. TraceId={TraceId}",
            context.Request.Method,
            context.Request.Path,
            fault.StatusCode,
            fault.Code,
            context.TraceIdentifier);

        if (context.Response.HasStarted)
        {
            // The response is already on the wire; there is nothing left to replace.
            _logger.LogWarning("Response had already started; could not write an error body.");
            return;
        }

        // Only in development: the message can carry table names, SQL and parameter
        // values, none of which belong in a production response.
        var detail = fault.SafeDetail
            ?? (_environment.IsDevelopment() ? exception.ToString() : GenericFaultDetail);

        context.Response.Clear();

        await ApiProblem.WriteAsync(context, ApiProblem.Create(context, fault.StatusCode, fault.Code, detail));
    }

    /// <summary>
    /// What a fault becomes on the wire. <c>SafeDetail</c> is set only when the message is
    /// known to be fit for a caller; otherwise the generic one is used.
    /// </summary>
    private readonly record struct Fault(int StatusCode, string Code, string? SafeDetail = null);

    private static Fault Classify(Exception exception)
    {
        // EF Core wraps the provider's exception in DbUpdateException, and the retrying
        // execution strategy can wrap that again, so the interesting one is rarely on top.
        for (var current = exception; current is not null; current = current.InnerException)
        {
            switch (current)
            {
                case DomainException domain:
                    return new Fault(StatusCodes.Status409Conflict, domain.Code, domain.Message);

                // A unique-constraint violation that got past the service's own check —
                // two requests racing to claim the same email, for example. 409 is the
                // honest answer.
                case PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }:
                    return new Fault(
                        StatusCodes.Status409Conflict,
                        ErrorCodes.UniqueViolation,
                        "Another record already uses one of those values.");

                // RestrictViolation is what PostgreSQL 18 reports when ON DELETE RESTRICT
                // blocks a delete; earlier versions report ForeignKeyViolation for both.
                case PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation or PostgresErrorCodes.RestrictViolation }:
                    return new Fault(
                        StatusCodes.Status409Conflict,
                        ErrorCodes.ForeignKeyViolation,
                        "The request references something that does not exist, or removes something still in use.");

                case PostgresException { SqlState: PostgresErrorCodes.CheckViolation or PostgresErrorCodes.NotNullViolation }:
                    return new Fault(
                        StatusCodes.Status409Conflict,
                        ErrorCodes.ConstraintViolation,
                        "The request would leave the data in a state the system does not allow.");

                case DbUpdateConcurrencyException:
                    return new Fault(
                        StatusCodes.Status409Conflict,
                        ErrorCodes.ConcurrentUpdate,
                        "Someone else changed this record while you were editing it. Reload and try again.");

                // The database is unreachable or refusing connections: the API is up, its
                // dependency is not.
                case NpgsqlException:
                    return new Fault(StatusCodes.Status503ServiceUnavailable, ErrorCodes.DatabaseUnavailable);

                case TimeoutException:
                    return new Fault(StatusCodes.Status504GatewayTimeout, ErrorCodes.DependencyTimeout);

                // Raised by the server itself for a request it could not read: a body over
                // the size limit, a truncated upload.
                case BadHttpRequestException badRequest:
                    return badRequest.StatusCode == StatusCodes.Status413PayloadTooLarge
                        ? new Fault(StatusCodes.Status413PayloadTooLarge, ErrorCodes.PayloadTooLarge, "The request body is too large.")
                        : new Fault(StatusCodes.Status400BadRequest, ErrorCodes.BadRequest, "The request could not be read.");
            }
        }

        return new Fault(StatusCodes.Status500InternalServerError, ErrorCodes.UnexpectedError);
    }
}

public static class ExceptionHandlingMiddlewareExtensions
{
    public static IApplicationBuilder UseInfraSphereExceptionHandling(this IApplicationBuilder app) =>
        app.UseMiddleware<ExceptionHandlingMiddleware>();
}
