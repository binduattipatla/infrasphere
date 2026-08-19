using InfraSphere.Api.Authorization;
using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Maintenance;
using InfraSphere.Domain.Constants;
using InfraSphere.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace InfraSphere.Api.Controllers;

/// <summary>
/// Work orders and maintenance plans.
/// </summary>
/// <remarks>
/// One endpoint per transition, each naming the permission that transition needs — so the
/// permission is visible on the route, and a role can be cut to exactly the moves it should
/// make. The rules about <em>who</em> and <em>when</em> are the service's.
/// </remarks>
[Authorize]
public sealed class MaintenanceController : ApiControllerBase
{
    private readonly IWorkOrderService _workOrders;
    private readonly IMaintenancePlanService _plans;

    public MaintenanceController(IWorkOrderService workOrders, IMaintenancePlanService plans)
    {
        _workOrders = workOrders;
        _plans = plans;
    }

    // -----------------------------------------------------------------
    // Work orders
    // -----------------------------------------------------------------

    [HttpGet("work-orders")]
    [RequiresPermission(Permissions.Maintenance.Read)]
    [ProducesResponseType(typeof(PagedResult<WorkOrderSummaryResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> SearchWorkOrders([FromQuery] WorkOrderSearchQuery query, CancellationToken cancellationToken)
        => ToActionResult(await _workOrders.SearchAsync(query, cancellationToken));

    [HttpGet("work-orders/{id:guid}")]
    [RequiresPermission(Permissions.Maintenance.Read)]
    [ProducesResponseType(typeof(WorkOrderDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetWorkOrder(Guid id, CancellationToken cancellationToken)
        => ToActionResult(await _workOrders.GetByIdAsync(id, cancellationToken));

    [HttpPost("work-orders")]
    [RequiresPermission(Permissions.Maintenance.Create)]
    [ProducesResponseType(typeof(WorkOrderDetailResponse), StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateWorkOrder([FromBody] CreateWorkOrderRequest request, CancellationToken cancellationToken)
    {
        var result = await _workOrders.CreateAsync(request, cancellationToken);
        return ToCreatedResult(result, nameof(GetWorkOrder), new { id = result.Value?.Id });
    }

    /// <summary>Title, description, priority, due date and estimate, until work starts. Send the <c>version</c>.</summary>
    [HttpPut("work-orders/{id:guid}")]
    [RequiresPermission(Permissions.Maintenance.Create)]
    [ProducesResponseType(typeof(WorkOrderDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateWorkOrder(Guid id, [FromBody] UpdateWorkOrderRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _workOrders.UpdateAsync(id, request, cancellationToken));

    [HttpPost("work-orders/{id:guid}/approve")]
    [RequiresPermission(Permissions.Maintenance.Approve)]
    public Task<IActionResult> Approve(Guid id, [FromBody] WorkOrderActionRequest request, CancellationToken cancellationToken)
        => Act(id, WorkOrderAction.Approve, request, cancellationToken);

    [HttpPost("work-orders/{id:guid}/reject")]
    [RequiresPermission(Permissions.Maintenance.Approve)]
    public Task<IActionResult> Reject(Guid id, [FromBody] WorkOrderActionRequest request, CancellationToken cancellationToken)
        => Act(id, WorkOrderAction.Reject, request, cancellationToken);

    /// <summary>Assigns or reassigns. <c>assigneeUserId</c>, <c>vendorId</c>, or both.</summary>
    [HttpPost("work-orders/{id:guid}/assign")]
    [RequiresPermission(Permissions.Maintenance.Assign)]
    public Task<IActionResult> Assign(Guid id, [FromBody] WorkOrderActionRequest request, CancellationToken cancellationToken)
        => Act(id, WorkOrderAction.Assign, request, cancellationToken);

    [HttpPost("work-orders/{id:guid}/start")]
    [RequiresPermission(Permissions.Maintenance.Complete)]
    public Task<IActionResult> Start(Guid id, [FromBody] WorkOrderActionRequest request, CancellationToken cancellationToken)
        => Act(id, WorkOrderAction.Start, request, cancellationToken);

    [HttpPost("work-orders/{id:guid}/hold")]
    [RequiresPermission(Permissions.Maintenance.Complete)]
    public Task<IActionResult> Hold(Guid id, [FromBody] WorkOrderActionRequest request, CancellationToken cancellationToken)
        => Act(id, WorkOrderAction.Hold, request, cancellationToken);

    [HttpPost("work-orders/{id:guid}/resume")]
    [RequiresPermission(Permissions.Maintenance.Complete)]
    public Task<IActionResult> Resume(Guid id, [FromBody] WorkOrderActionRequest request, CancellationToken cancellationToken)
        => Act(id, WorkOrderAction.Resume, request, cancellationToken);

    [HttpPost("work-orders/{id:guid}/complete")]
    [RequiresPermission(Permissions.Maintenance.Complete)]
    public Task<IActionResult> Complete(Guid id, [FromBody] WorkOrderActionRequest request, CancellationToken cancellationToken)
        => Act(id, WorkOrderAction.Complete, request, cancellationToken);

    /// <summary>Signs off completed work. Refused for the person who completed it.</summary>
    [HttpPost("work-orders/{id:guid}/verify")]
    [RequiresPermission(Permissions.Maintenance.Approve)]
    public Task<IActionResult> Verify(Guid id, [FromBody] WorkOrderActionRequest request, CancellationToken cancellationToken)
        => Act(id, WorkOrderAction.Verify, request, cancellationToken);

    [HttpPost("work-orders/{id:guid}/reopen")]
    [RequiresPermission(Permissions.Maintenance.Approve)]
    public Task<IActionResult> Reopen(Guid id, [FromBody] WorkOrderActionRequest request, CancellationToken cancellationToken)
        => Act(id, WorkOrderAction.Reopen, request, cancellationToken);

    [HttpPost("work-orders/{id:guid}/close")]
    [RequiresPermission(Permissions.Maintenance.Approve)]
    public Task<IActionResult> Close(Guid id, [FromBody] WorkOrderActionRequest request, CancellationToken cancellationToken)
        => Act(id, WorkOrderAction.Close, request, cancellationToken);

    [HttpPost("work-orders/{id:guid}/cancel")]
    [RequiresPermission(Permissions.Maintenance.Assign)]
    public Task<IActionResult> Cancel(Guid id, [FromBody] WorkOrderActionRequest request, CancellationToken cancellationToken)
        => Act(id, WorkOrderAction.Cancel, request, cancellationToken);

    /// <summary>A note, time spent, or a part used.</summary>
    [HttpPost("work-orders/{id:guid}/logs")]
    [RequiresPermission(Permissions.Maintenance.Complete)]
    [ProducesResponseType(typeof(WorkOrderDetailResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> AddLog(Guid id, [FromBody] AddWorkOrderLogRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _workOrders.AddLogAsync(id, request, cancellationToken));

    [HttpPut("work-orders/{id:guid}/tasks/{taskId:guid}")]
    [RequiresPermission(Permissions.Maintenance.Complete)]
    [ProducesResponseType(typeof(WorkOrderDetailResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateTask(Guid id, Guid taskId, [FromBody] UpdateWorkOrderTaskRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _workOrders.SetTaskDoneAsync(id, taskId, request.IsDone, cancellationToken));

    /// <summary>The people who can be given maintenance work at a site, with their open workload.</summary>
    [HttpGet("assignees")]
    [RequiresPermission(Permissions.Maintenance.Assign)]
    [ProducesResponseType(typeof(IReadOnlyList<AssigneeResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ListAssignees([FromQuery] Guid siteId, CancellationToken cancellationToken)
        => ToActionResult(await _workOrders.ListAssigneesAsync(siteId, cancellationToken));

    // -----------------------------------------------------------------
    // Plans
    // -----------------------------------------------------------------

    [HttpGet("plans")]
    [RequiresPermission(Permissions.Maintenance.Read)]
    [ProducesResponseType(typeof(IReadOnlyList<MaintenancePlanResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ListPlans([FromQuery] Guid? siteId, CancellationToken cancellationToken)
        => ToActionResult(await _plans.ListAsync(siteId, cancellationToken));

    [HttpGet("plans/{id:guid}")]
    [RequiresPermission(Permissions.Maintenance.Read)]
    [ProducesResponseType(typeof(MaintenancePlanResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPlan(Guid id, CancellationToken cancellationToken)
        => ToActionResult(await _plans.GetByIdAsync(id, cancellationToken));

    [HttpPost("plans")]
    [RequiresPermission(Permissions.Maintenance.ManagePpm)]
    [ProducesResponseType(typeof(MaintenancePlanResponse), StatusCodes.Status201Created)]
    public async Task<IActionResult> CreatePlan([FromBody] CreateMaintenancePlanRequest request, CancellationToken cancellationToken)
    {
        var result = await _plans.CreateAsync(request, cancellationToken);
        return ToCreatedResult(result, nameof(GetPlan), new { id = result.Value?.Id });
    }

    [HttpPut("plans/{id:guid}")]
    [RequiresPermission(Permissions.Maintenance.ManagePpm)]
    [ProducesResponseType(typeof(MaintenancePlanResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdatePlan(Guid id, [FromBody] UpdateMaintenancePlanRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _plans.UpdateAsync(id, request, cancellationToken));

    /// <summary>Raises the work that has fallen due now, rather than waiting for the scheduler.</summary>
    [HttpPost("plans/generate")]
    [RequiresPermission(Permissions.Maintenance.ManagePpm)]
    [ProducesResponseType(typeof(PpmGenerationResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> GeneratePlans(CancellationToken cancellationToken)
        => ToActionResult(await _plans.GenerateDueAsync(cancellationToken));

    private async Task<IActionResult> Act(Guid id, WorkOrderAction action, WorkOrderActionRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _workOrders.ApplyAsync(id, action, request, cancellationToken));
}
