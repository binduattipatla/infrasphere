using System.Security.Claims;
using InfraSphere.Api.Common;
using InfraSphere.Application.Common;
using Microsoft.AspNetCore.Mvc;

namespace InfraSphere.Api.Controllers;

/// <summary>
/// Shared plumbing for every controller: the one place a <see cref="Result"/> becomes an
/// HTTP response.
/// </summary>
/// <remarks>
/// Keeping the mapping here rather than in each action means status codes stay consistent
/// across the API, and a service can change what it returns without a controller having
/// to be edited to match.
/// </remarks>
[ApiController]
[Route("api/v1/[controller]")]
[Produces("application/json")]
public abstract class ApiControllerBase : ControllerBase
{
    /// <summary>The signed-in user's id, or null when the request is anonymous.</summary>
    protected Guid? CurrentUserId =>
        Guid.TryParse(User.FindFirstValue(InfraSphereClaims.Subject), out var id) ? id : null;

    /// <summary>
    /// The signed-in user's id on an endpoint that requires authentication.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// If there is no authenticated user. That means <c>[Authorize]</c> is missing from the
    /// action — a coding error, not something a caller can trigger, so it fails loudly.
    /// </exception>
    protected Guid RequireCurrentUserId() =>
        CurrentUserId ?? throw new InvalidOperationException(
            "This action requires an authenticated user but no subject claim was present. " +
            "Check that the action or controller carries [Authorize].");

    protected IActionResult ToActionResult(Result result) =>
        result.Succeeded ? NoContent() : Failure(result);

    protected IActionResult ToActionResult<T>(Result<T> result) =>
        result.Succeeded ? Ok(result.Value) : Failure(result);

    /// <summary>Maps a successful create onto 201 with a Location header.</summary>
    protected IActionResult ToCreatedResult<T>(Result<T> result, string actionName, object routeValues) =>
        result.Succeeded
            ? CreatedAtAction(actionName, routeValues, result.Value)
            : Failure(result);

    private IActionResult Failure(Result result)
    {
        var statusCode = result.Status switch
        {
            ResultStatus.ValidationFailed => StatusCodes.Status400BadRequest,
            ResultStatus.Unauthorized => StatusCodes.Status401Unauthorized,
            ResultStatus.Forbidden => StatusCodes.Status403Forbidden,
            ResultStatus.NotFound => StatusCodes.Status404NotFound,
            ResultStatus.Conflict => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status500InternalServerError
        };

        return new ApiProblemResult(ApiProblem.Create(
            HttpContext,
            statusCode,
            // The stable code the frontend switches on. Detail is prose and may be reworded.
            result.Code ?? ErrorCodes.RequestFailed,
            result.Message,
            result.Errors));
    }
}
