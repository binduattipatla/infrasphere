using InfraSphere.Api.Authorization;
using InfraSphere.Application.Abstractions;
using InfraSphere.Application.DTOs.Roles;
using InfraSphere.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace InfraSphere.Api.Controllers;

/// <summary>Role administration and the permission catalogue that populates the picker.</summary>
[Authorize]
public sealed class RolesController : ApiControllerBase
{
    private readonly IRoleService _roleService;

    public RolesController(IRoleService roleService) => _roleService = roleService;

    [HttpGet]
    [RequiresPermission(Permissions.Roles.Read)]
    [ProducesResponseType(typeof(IReadOnlyList<RoleSummaryResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
        => ToActionResult(await _roleService.ListAsync(cancellationToken));

    /// <summary>
    /// Every permission the platform knows about, grouped by module. Backs the permission
    /// picker, so it is readable by anyone who can read roles.
    /// </summary>
    [HttpGet("permissions")]
    [RequiresPermission(Permissions.Roles.Read)]
    [ProducesResponseType(typeof(IReadOnlyList<PermissionModuleResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ListPermissions(CancellationToken cancellationToken)
        => ToActionResult(await _roleService.ListPermissionsAsync(cancellationToken));

    // No route name: names are application-wide, and two controllers each calling theirs
    // "GetById" fails route validation at startup. CreatedAtAction resolves by action.
    [HttpGet("{id:guid}")]
    [RequiresPermission(Permissions.Roles.Read)]
    [ProducesResponseType(typeof(RoleDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
        => ToActionResult(await _roleService.GetByIdAsync(id, cancellationToken));

    [HttpPost]
    [RequiresPermission(Permissions.Roles.Manage)]
    [ProducesResponseType(typeof(RoleDetailResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create([FromBody] CreateRoleRequest request, CancellationToken cancellationToken)
    {
        var result = await _roleService.CreateAsync(request, cancellationToken);
        return ToCreatedResult(result, nameof(GetById), new { id = result.Value?.Id });
    }

    /// <summary>Renames a role or updates its description. Built-in roles cannot be renamed.</summary>
    [HttpPut("{id:guid}")]
    [RequiresPermission(Permissions.Roles.Manage)]
    [ProducesResponseType(typeof(RoleDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateRoleRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _roleService.UpdateAsync(id, request, cancellationToken));

    /// <summary>
    /// Replaces the role's permissions with the supplied set. Allowed on built-in roles —
    /// what a role may do is configuration; its name and existence are not.
    /// </summary>
    [HttpPut("{id:guid}/permissions")]
    [RequiresPermission(Permissions.Roles.ManagePermissions)]
    [ProducesResponseType(typeof(RoleDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdatePermissions(Guid id, [FromBody] UpdateRolePermissionsRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _roleService.UpdatePermissionsAsync(id, request, cancellationToken));

    /// <summary>Deletes a custom role. Refused if it is built-in or still assigned to anyone.</summary>
    [HttpDelete("{id:guid}")]
    [RequiresPermission(Permissions.Roles.Manage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
        => ToActionResult(await _roleService.DeleteAsync(id, cancellationToken));
}
