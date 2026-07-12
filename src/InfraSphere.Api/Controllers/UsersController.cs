using InfraSphere.Api.Authorization;
using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Users;
using InfraSphere.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace InfraSphere.Api.Controllers;

/// <summary>
/// User administration. Every action names the permission it needs; none of them checks
/// for a role.
/// </summary>
[Authorize]
public sealed class UsersController : ApiControllerBase
{
    private readonly IUserService _userService;

    public UsersController(IUserService userService) => _userService = userService;

    /// <summary>Paged, filterable user directory.</summary>
    [HttpGet]
    [RequiresPermission(Permissions.Users.Read)]
    [ProducesResponseType(typeof(PagedResult<UserSummaryResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Search([FromQuery] UserSearchQuery query, CancellationToken cancellationToken)
        => ToActionResult(await _userService.SearchAsync(query, cancellationToken));

    /// <summary>One user, with roles, effective permissions and site scope.</summary>
    // No route name: names are application-wide, and two controllers each calling theirs
    // "GetById" fails route validation at startup. CreatedAtAction resolves by action.
    [HttpGet("{id:guid}")]
    [RequiresPermission(Permissions.Users.Read)]
    [ProducesResponseType(typeof(UserDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
        => ToActionResult(await _userService.GetByIdAsync(id, cancellationToken));

    /// <summary>
    /// Creates an account on someone's behalf. Omit the password and the user sets their
    /// own through the forgot-password flow.
    /// </summary>
    [HttpPost]
    [RequiresPermission(Permissions.Users.Create)]
    [ProducesResponseType(typeof(UserDetailResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create([FromBody] CreateUserRequest request, CancellationToken cancellationToken)
    {
        var result = await _userService.CreateAsync(request, cancellationToken);
        return ToCreatedResult(result, nameof(GetById), new { id = result.Value?.Id });
    }

    /// <summary>Updates a user's profile and site scope. Roles and status have their own endpoints.</summary>
    [HttpPut("{id:guid}")]
    [RequiresPermission(Permissions.Users.Update)]
    [ProducesResponseType(typeof(UserDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateUserRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _userService.UpdateAsync(id, request, cancellationToken));

    /// <summary>
    /// Activates, suspends or deactivates an account. Refused for your own account, and
    /// refused if it would leave no one able to manage roles.
    /// </summary>
    [HttpPut("{id:guid}/status")]
    [RequiresPermission(Permissions.Users.Deactivate)]
    [ProducesResponseType(typeof(UserDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateStatus(Guid id, [FromBody] UpdateUserStatusRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _userService.UpdateStatusAsync(id, request, cancellationToken));

    /// <summary>
    /// Replaces a user's roles with the supplied set. Same two guards as the status
    /// endpoint: not yourself, and not the last administrator.
    /// </summary>
    [HttpPut("{id:guid}/roles")]
    [RequiresPermission(Permissions.Users.AssignRoles)]
    [ProducesResponseType(typeof(UserDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> AssignRoles(Guid id, [FromBody] AssignRolesRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _userService.AssignRolesAsync(id, request, cancellationToken));
}
