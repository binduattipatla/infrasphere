using InfraSphere.Api.Authorization;
using InfraSphere.Application.Abstractions;
using InfraSphere.Application.DTOs.Space;
using InfraSphere.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace InfraSphere.Api.Controllers;

/// <summary>Workspaces, allocations, occupancy and utilisation.</summary>
[Authorize]
public sealed class SpaceController : ApiControllerBase
{
    private readonly ISpaceService _space;

    public SpaceController(ISpaceService space) => _space = space;

    /// <summary>A site's workspaces, optionally under one location, with who holds them today.</summary>
    [HttpGet("workspaces")]
    [RequiresPermission(Permissions.Space.Read)]
    [ProducesResponseType(typeof(IReadOnlyList<WorkspaceResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ListWorkspaces([FromQuery] Guid siteId, [FromQuery] Guid? locationId, CancellationToken cancellationToken)
        => ToActionResult(await _space.ListWorkspacesAsync(siteId, locationId, cancellationToken));

    [HttpGet("workspaces/{id:guid}")]
    [RequiresPermission(Permissions.Space.Read)]
    [ProducesResponseType(typeof(WorkspaceResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetWorkspace(Guid id, CancellationToken cancellationToken)
        => ToActionResult(await _space.GetWorkspaceAsync(id, cancellationToken));

    [HttpPost("workspaces")]
    [RequiresPermission(Permissions.Space.Manage)]
    [ProducesResponseType(typeof(WorkspaceResponse), StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateWorkspace([FromBody] CreateWorkspaceRequest request, CancellationToken cancellationToken)
    {
        var result = await _space.CreateWorkspaceAsync(request, cancellationToken);
        return ToCreatedResult(result, nameof(GetWorkspace), new { id = result.Value?.Id });
    }

    [HttpPut("workspaces/{id:guid}")]
    [RequiresPermission(Permissions.Space.Manage)]
    [ProducesResponseType(typeof(WorkspaceResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateWorkspace(Guid id, [FromBody] UpdateWorkspaceRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _space.UpdateWorkspaceAsync(id, request, cancellationToken));

    [HttpGet("workspaces/{id:guid}/allocations")]
    [RequiresPermission(Permissions.Space.Read)]
    [ProducesResponseType(typeof(IReadOnlyList<AllocationResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ListAllocations(Guid id, CancellationToken cancellationToken)
        => ToActionResult(await _space.ListAllocationsAsync(id, cancellationToken));

    /// <summary>Allocates to a person or team. Refused beyond the workspace's capacity for overlapping dates.</summary>
    [HttpPost("workspaces/{id:guid}/allocations")]
    [RequiresPermission(Permissions.Space.Manage)]
    [ProducesResponseType(typeof(WorkspaceResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> Allocate(Guid id, [FromBody] AllocateWorkspaceRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _space.AllocateAsync(id, request, cancellationToken));

    [HttpPost("workspaces/{id:guid}/allocations/{allocationId:guid}/end")]
    [RequiresPermission(Permissions.Space.Manage)]
    [ProducesResponseType(typeof(WorkspaceResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> EndAllocation(Guid id, Guid allocationId, [FromBody] EndAllocationRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _space.EndAllocationAsync(id, allocationId, request, cancellationToken));

    /// <summary>A headcount for a location at a moment. A duplicate reading is refused.</summary>
    [HttpPost("occupancy")]
    [RequiresPermission(Permissions.Space.Manage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> RecordOccupancy([FromBody] RecordOccupancyRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _space.RecordOccupancyAsync(request, cancellationToken));

    /// <summary>Capacity, allocation and occupancy per location. Defaults to the last 30 days.</summary>
    [HttpGet("utilisation")]
    [RequiresPermission(Permissions.Space.Read)]
    [ProducesResponseType(typeof(UtilisationResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> Utilisation([FromQuery] Guid siteId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken cancellationToken)
        => ToActionResult(await _space.GetUtilisationAsync(siteId, from, to, cancellationToken));
}
