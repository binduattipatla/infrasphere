using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Maintenance;
using InfraSphere.Domain.Constants;
using InfraSphere.Domain.Entities;
using InfraSphere.Domain.Enums;

namespace InfraSphere.Application.Services;

/// <summary>
/// Work orders: raising them, and moving them through the state machine.
/// </summary>
/// <remarks>
/// The endpoint checks the permission an action needs (<see cref="WorkOrder.RequiredPermissions"/>);
/// this service checks everything that depends on the work order itself:
/// <list type="bullet">
/// <item><b>Scope.</b> A work order at a site the caller cannot see is not found.</item>
/// <item><b>The transition table.</b> <see cref="WorkOrder.Transitions"/> decides what may
/// follow what; this class never sets a status itself.</item>
/// <item><b>Who.</b> Only the assignee starts, pauses and completes a job — unless the caller
/// can assign work, which is how a supervisor closes out for someone off sick. Nobody
/// verifies their own work.</item>
/// <item><b>Evidence.</b> Putting on hold, cancelling, rejecting and reopening need a reason;
/// completing needs every checklist item ticked.</item>
/// </list>
/// Every transition writes a status-change entry to the work order's log in the same unit
/// of work, so the log is the history.
/// </remarks>
public sealed class WorkOrderService : IWorkOrderService
{
    private static readonly WorkOrderAction[] ActionsNeedingReason =
    {
        WorkOrderAction.Hold,
        WorkOrderAction.Cancel,
        WorkOrderAction.Reject,
        WorkOrderAction.Reopen
    };

    private static readonly WorkOrderAction[] AssigneeActions =
    {
        WorkOrderAction.Start,
        WorkOrderAction.Hold,
        WorkOrderAction.Resume,
        WorkOrderAction.Complete
    };

    private readonly IWorkOrderRepository _workOrders;
    private readonly IAssetRepository _assets;
    private readonly ILocationRepository _locations;
    private readonly ISiteRepository _sites;
    private readonly IAssigneeDirectory _assignees;
    private readonly ISiteScopeProvider _scope;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IDateTimeProvider _clock;
    private readonly IAuditLogger _audit;
    private readonly ICurrentUser _currentUser;
    private readonly MaintenanceOptions _options;
    private readonly IVendorAccess _vendors;
    private readonly IServiceRequestLink _serviceRequests;

    public WorkOrderService(
        IWorkOrderRepository workOrders,
        IAssetRepository assets,
        ILocationRepository locations,
        ISiteRepository sites,
        IAssigneeDirectory assignees,
        ISiteScopeProvider scope,
        IUnitOfWork unitOfWork,
        IDateTimeProvider clock,
        IAuditLogger audit,
        ICurrentUser currentUser,
        MaintenanceOptions options,
        IVendorAccess vendors,
        IServiceRequestLink serviceRequests)
    {
        _workOrders = workOrders;
        _assets = assets;
        _locations = locations;
        _sites = sites;
        _assignees = assignees;
        _scope = scope;
        _unitOfWork = unitOfWork;
        _clock = clock;
        _audit = audit;
        _currentUser = currentUser;
        _options = options;
        _vendors = vendors;
        _serviceRequests = serviceRequests;
    }

    // -----------------------------------------------------------------
    // Reads
    // -----------------------------------------------------------------

    public async Task<Result<PagedResult<WorkOrderSummaryResponse>>> SearchAsync(WorkOrderSearchQuery query, CancellationToken cancellationToken = default)
    {
        var scope = await _scope.GetCurrentAsync(cancellationToken);
        var vendorId = await _vendors.GetCallerVendorIdAsync(cancellationToken);

        if (query.SiteId is { } siteId && vendorId is null && !scope.Includes(siteId))
        {
            return Result<PagedResult<WorkOrderSummaryResponse>>.Success(PagedResult<WorkOrderSummaryResponse>.Empty(query.Page, query.PageSize));
        }

        var page = await _workOrders.SearchAsync(new WorkOrderSearchCriteria
        {
            Query = query,
            Scope = scope,
            VendorId = vendorId,
            AssignedToUserId = query.AssignedToMe ? _currentUser.UserId : query.AssignedToUserId,
            UtcNow = _clock.UtcNow
        }, cancellationToken);

        return Result<PagedResult<WorkOrderSummaryResponse>>.Success(page);
    }

    public async Task<Result<WorkOrderDetailResponse>> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var workOrder = await FindVisibleAsync(id, cancellationToken);
        return workOrder is null ? NotFound() : await DetailAsync(workOrder, cancellationToken);
    }

    public async Task<Result<IReadOnlyList<AssigneeResponse>>> ListAssigneesAsync(Guid siteId, CancellationToken cancellationToken = default)
    {
        var scope = await _scope.GetCurrentAsync(cancellationToken);
        if (!scope.Includes(siteId))
        {
            return Result<IReadOnlyList<AssigneeResponse>>.NotFound(ErrorCodes.SiteNotFound, "That site does not exist.");
        }

        return Result<IReadOnlyList<AssigneeResponse>>.Success(await _assignees.ListForSiteAsync(siteId, cancellationToken));
    }

    // -----------------------------------------------------------------
    // Raising and editing
    // -----------------------------------------------------------------

    public async Task<Result<WorkOrderDetailResponse>> CreateAsync(CreateWorkOrderRequest request, CancellationToken cancellationToken = default)
    {
        var scope = await _scope.GetCurrentAsync(cancellationToken);
        if (!scope.Includes(request.SiteId))
        {
            return Result<WorkOrderDetailResponse>.Forbidden(ErrorCodes.SiteOutOfScope, "You do not have access to that site.");
        }

        var site = await _sites.FindByIdAsync(request.SiteId, cancellationToken);
        if (site is null)
        {
            return Result<WorkOrderDetailResponse>.NotFound(ErrorCodes.SiteNotFound, "That site does not exist.");
        }

        if (request.Type == WorkOrderType.Preventive)
        {
            return Invalid("type", ErrorCodes.InvalidRequest, "Preventive work orders are raised by maintenance plans.");
        }

        if (request.EstimatedCost is not null && string.IsNullOrWhiteSpace(request.CurrencyCode))
        {
            return Invalid("currencyCode", ErrorCodes.CurrencyRequired, "Give the currency of the estimated cost.");
        }

        var locationId = request.LocationId;

        if (request.AssetId is { } assetId)
        {
            var asset = await _assets.FindByIdAsync(assetId, cancellationToken);
            if (asset is null || asset.SiteId != request.SiteId)
            {
                return Invalid("assetId", ErrorCodes.AssetNotFound, "The asset must be at the work order's site.");
            }

            if (!asset.CanBeMaintained)
            {
                return Invalid("assetId", ErrorCodes.AssetIsRetired, "This asset has been retired. Work cannot be raised against it.");
            }

            locationId ??= asset.LocationId;
        }

        if (locationId is { } lid)
        {
            var location = await _locations.FindByIdAsync(lid, cancellationToken);
            if (location is null || location.SiteId != request.SiteId)
            {
                return Invalid("locationId", ErrorCodes.LocationInOtherSite, "The location must be at the work order's site.");
            }
        }

        var now = _clock.UtcNow;

        var workOrder = new WorkOrder
        {
            Id = Guid.NewGuid(),
            Type = request.Type,
            Priority = request.Priority,
            Title = request.Title.Trim(),
            Description = Clean(request.Description),
            SiteId = request.SiteId,
            AssetId = request.AssetId,
            LocationId = locationId,
            RequestedByUserId = _currentUser.UserId,
            DueAtUtc = request.DueAtUtc,
            EstimatedCost = request.EstimatedCost,
            CurrencyCode = Clean(request.CurrencyCode)?.ToUpperInvariant(),
            ServiceRequestId = request.ServiceRequestId
        };

        _workOrders.Add(workOrder);
        _workOrders.AddLog(Log(workOrder, WorkOrderLogType.StatusChange, now, l =>
        {
            l.ToStatus = WorkOrderStatus.Draft;
            l.Notes = "Raised";
        }));

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return await DetailAsync(workOrder, cancellationToken);
    }

    public async Task<Result<WorkOrderDetailResponse>> UpdateAsync(Guid id, UpdateWorkOrderRequest request, CancellationToken cancellationToken = default)
    {
        var workOrder = await FindVisibleAsync(id, cancellationToken);
        if (workOrder is null)
        {
            return NotFound();
        }

        if (!workOrder.IsEditable)
        {
            return Result<WorkOrderDetailResponse>.Conflict(ErrorCodes.WorkOrderNotEditable, "Work has started on this job. Use the log to record changes.");
        }

        var version = request.Version!.Value;
        if (workOrder.Version != version)
        {
            return Result<WorkOrderDetailResponse>.Conflict(ErrorCodes.ConcurrentUpdate, "Someone else has changed this work order since you opened it. Reload it and try again.");
        }

        _workOrders.SetExpectedVersion(workOrder, version);

        // The cost is what was signed off. Changing it after approval would let an
        // approved £400 job quietly become a £40,000 one.
        var costChanged = request.EstimatedCost != workOrder.EstimatedCost;
        if (costChanged && workOrder.Status == WorkOrderStatus.Approved)
        {
            return Result<WorkOrderDetailResponse>.Conflict(ErrorCodes.WorkOrderNotEditable, "The estimate has been approved and cannot be changed. Cancel and raise a new work order instead.");
        }

        if (request.EstimatedCost is not null && string.IsNullOrWhiteSpace(request.CurrencyCode))
        {
            return Invalid("currencyCode", ErrorCodes.CurrencyRequired, "Give the currency of the estimated cost.");
        }

        workOrder.Title = request.Title.Trim();
        workOrder.Description = Clean(request.Description);
        workOrder.Priority = request.Priority;
        workOrder.DueAtUtc = request.DueAtUtc;
        workOrder.EstimatedCost = request.EstimatedCost;
        workOrder.CurrencyCode = Clean(request.CurrencyCode)?.ToUpperInvariant();

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return await DetailAsync(workOrder, cancellationToken);
    }

    // -----------------------------------------------------------------
    // The state machine
    // -----------------------------------------------------------------

    public async Task<Result<WorkOrderDetailResponse>> ApplyAsync(Guid id, WorkOrderAction action, WorkOrderActionRequest request, CancellationToken cancellationToken = default)
    {
        var workOrder = await FindVisibleAsync(id, cancellationToken);
        if (workOrder is null)
        {
            return NotFound();
        }

        if (!workOrder.CanApply(action))
        {
            return Result<WorkOrderDetailResponse>.Conflict(
                ErrorCodes.WorkOrderInvalidTransition,
                $"A work order that is {workOrder.Status} cannot be {WorkOrder.Describe(action)}.");
        }

        var notes = Clean(request.Notes);
        if (notes is null && ActionsNeedingReason.Contains(action))
        {
            return Invalid("notes", ErrorCodes.ReasonRequired, $"Say why the work order is being {WorkOrder.Describe(action)}.");
        }

        var refusal = await CheckActorAsync(workOrder, action, cancellationToken);
        if (refusal is not null)
        {
            return refusal;
        }

        var now = _clock.UtcNow;

        if (action == WorkOrderAction.Assign)
        {
            var assignment = await AssignAsync(workOrder, request, now, cancellationToken);
            if (assignment is not null)
            {
                return assignment;
            }
        }

        if (action == WorkOrderAction.Complete && workOrder.Tasks.Any(t => !t.IsDone))
        {
            return Result<WorkOrderDetailResponse>.Conflict(
                ErrorCodes.WorkOrderTasksIncomplete,
                "Tick off every checklist item before completing the work order.");
        }

        var from = workOrder.Apply(action, now, _currentUser.UserId, notes);

        if (action == WorkOrderAction.Complete)
        {
            workOrder.CompletionNotes = notes;
        }

        _workOrders.AddLog(Log(workOrder, WorkOrderLogType.StatusChange, now, l =>
        {
            l.FromStatus = from;
            l.ToStatus = workOrder.Status;
            l.Notes = notes;
        }));

        if (action is WorkOrderAction.Approve or WorkOrderAction.Reject)
        {
            _workOrders.AddApproval(new WorkOrderApproval
            {
                Id = Guid.NewGuid(),
                WorkOrderId = workOrder.Id,
                Decision = action == WorkOrderAction.Approve ? ApprovalDecision.Approved : ApprovalDecision.Rejected,
                Amount = workOrder.EstimatedCost,
                Notes = notes,
                DecidedByUserId = _currentUser.UserId,
                ActorEmail = _currentUser.Email,
                DecidedAtUtc = now
            });
        }

        // Finished work on an asset is part of that asset's story, so it goes on the
        // asset's own timeline as well.
        if (action == WorkOrderAction.Complete && workOrder.AssetId is { } assetId)
        {
            _assets.AddEvent(new AssetLifecycleEvent
            {
                AssetId = assetId,
                EventType = AssetLifecycleEventType.Serviced,
                OccurredAtUtc = now,
                PerformedByUserId = _currentUser.UserId,
                ActorEmail = _currentUser.Email,
                Notes = $"{workOrder.Reference}: {workOrder.Title}",
                Details = System.Text.Json.JsonSerializer.Serialize(new { workOrderId = workOrder.Id })
            });
        }

        // Escalation runs both ways: the ticket that raised this work is resolved by it.
        if (action == WorkOrderAction.Complete && workOrder.ServiceRequestId is { } ticketId)
        {
            await _serviceRequests.ResolveFromWorkOrderAsync(ticketId, workOrder.Reference, notes, now, cancellationToken);
        }

        if (action is WorkOrderAction.Approve or WorkOrderAction.Reject or WorkOrderAction.Verify or WorkOrderAction.Cancel)
        {
            _audit.Write(new AuditEntry
            {
                EventType = action switch
                {
                    WorkOrderAction.Approve => AuditEvents.WorkOrderApproved,
                    WorkOrderAction.Reject => AuditEvents.WorkOrderRejected,
                    WorkOrderAction.Verify => AuditEvents.WorkOrderVerified,
                    _ => AuditEvents.WorkOrderCancelled
                },
                UserId = _currentUser.UserId,
                ActorEmail = _currentUser.Email,
                EntityType = nameof(WorkOrder),
                EntityId = workOrder.Id.ToString(),
                Details = new Dictionary<string, object?>
                {
                    ["reference"] = workOrder.Reference,
                    ["estimatedCost"] = workOrder.EstimatedCost,
                    ["notes"] = notes
                }
            });
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return await DetailAsync(workOrder, cancellationToken);
    }

    public async Task<Result<WorkOrderDetailResponse>> AddLogAsync(Guid id, AddWorkOrderLogRequest request, CancellationToken cancellationToken = default)
    {
        var workOrder = await FindVisibleAsync(id, cancellationToken);
        if (workOrder is null)
        {
            return NotFound();
        }

        if (!await CanLogWorkAsync(workOrder, cancellationToken))
        {
            return Result<WorkOrderDetailResponse>.Forbidden(ErrorCodes.WorkOrderNotAssignee, "Only the assignee, or someone who can assign work, may log work on this job.");
        }

        if (workOrder.IsTerminal)
        {
            return Result<WorkOrderDetailResponse>.Conflict(ErrorCodes.WorkOrderNotEditable, "This work order is closed.");
        }

        decimal? cost;
        switch (request.Type)
        {
            case WorkOrderLogType.Labour when request.LabourMinutes is null:
                return Invalid("labourMinutes", ErrorCodes.InvalidRequest, "Say how long the work took.");
            case WorkOrderLogType.Part when string.IsNullOrWhiteSpace(request.PartDescription) || request.Quantity is null:
                return Invalid("partDescription", ErrorCodes.InvalidRequest, "Say which part was used, and how many.");
            case WorkOrderLogType.Note when string.IsNullOrWhiteSpace(request.Notes):
                return Invalid("notes", ErrorCodes.InvalidRequest, "A note needs some text.");
            case WorkOrderLogType.StatusChange or WorkOrderLogType.Assignment:
                return Invalid("type", ErrorCodes.InvalidRequest, "Status and assignment entries are written by the system.");
            case WorkOrderLogType.Part:
                cost = request.UnitCost is { } unit ? Math.Round(unit * request.Quantity!.Value, 2) : null;
                break;
            default:
                cost = request.Cost;
                break;
        }

        _workOrders.AddLog(Log(workOrder, request.Type, _clock.UtcNow, l =>
        {
            l.Notes = Clean(request.Notes);
            l.LabourMinutes = request.Type == WorkOrderLogType.Labour ? request.LabourMinutes : null;
            l.PartDescription = request.Type == WorkOrderLogType.Part ? request.PartDescription!.Trim() : null;
            l.Quantity = request.Type == WorkOrderLogType.Part ? request.Quantity : null;
            l.UnitCost = request.Type == WorkOrderLogType.Part ? request.UnitCost : null;
            l.Cost = cost;
        }));

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return await DetailAsync(workOrder, cancellationToken);
    }

    public async Task<Result<WorkOrderDetailResponse>> SetTaskDoneAsync(Guid id, Guid taskId, bool isDone, CancellationToken cancellationToken = default)
    {
        var workOrder = await FindVisibleAsync(id, cancellationToken);
        if (workOrder is null)
        {
            return NotFound();
        }

        var task = workOrder.Tasks.FirstOrDefault(t => t.Id == taskId);
        if (task is null)
        {
            return Result<WorkOrderDetailResponse>.NotFound(ErrorCodes.WorkOrderNotFound, "That checklist item does not exist on this work order.");
        }

        if (!await CanLogWorkAsync(workOrder, cancellationToken))
        {
            return Result<WorkOrderDetailResponse>.Forbidden(ErrorCodes.WorkOrderNotAssignee, "Only the assignee, or someone who can assign work, may tick off the checklist.");
        }

        if (!workOrder.IsOpen)
        {
            return Result<WorkOrderDetailResponse>.Conflict(ErrorCodes.WorkOrderNotEditable, "The checklist can only be changed while the job is assigned or in progress.");
        }

        task.IsDone = isDone;
        task.DoneAtUtc = isDone ? _clock.UtcNow : null;
        task.DoneByUserId = isDone ? _currentUser.UserId : null;

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return await DetailAsync(workOrder, cancellationToken);
    }

    // -----------------------------------------------------------------
    // Rules
    // -----------------------------------------------------------------

    /// <summary>
    /// The rules about <em>who</em>, beyond the permission the endpoint already checked.
    /// Returns null when the caller may proceed.
    /// </summary>
    private async Task<Result<WorkOrderDetailResponse>?> CheckActorAsync(WorkOrder workOrder, WorkOrderAction action, CancellationToken cancellationToken)
    {
        if (!_currentUser.HasPermission(WorkOrder.RequiredPermissions[action]))
        {
            return Result<WorkOrderDetailResponse>.Forbidden(ErrorCodes.PermissionDenied, "You do not have permission to do that.");
        }

        if (AssigneeActions.Contains(action) && !await IsAssigneeOrSupervisorAsync(workOrder, cancellationToken))
        {
            return Result<WorkOrderDetailResponse>.Forbidden(
                ErrorCodes.WorkOrderNotAssignee,
                "Only the person or vendor the job is assigned to can do that.");
        }

        if (action == WorkOrderAction.Verify && workOrder.CompletedByUserId is { } completer && completer == _currentUser.UserId)
        {
            return Result<WorkOrderDetailResponse>.Forbidden(
                ErrorCodes.WorkOrderSelfVerification,
                "You completed this job, so someone else has to verify it.");
        }

        return null;
    }

    private async Task<Result<WorkOrderDetailResponse>?> AssignAsync(WorkOrder workOrder, WorkOrderActionRequest request, DateTime now, CancellationToken cancellationToken)
    {
        if (workOrder.Status == WorkOrderStatus.Draft && workOrder.NeedsApproval(_options.ApprovalThreshold))
        {
            return Result<WorkOrderDetailResponse>.Conflict(
                ErrorCodes.WorkOrderApprovalRequired,
                $"The estimate is above {_options.ApprovalThreshold:N0}, so it must be approved before anyone is assigned.");
        }

        if (request.AssigneeUserId is null && request.VendorId is null)
        {
            return Invalid("assigneeUserId", ErrorCodes.WorkOrderInvalidAssignee, "Choose a technician or a vendor.");
        }

        if (request.AssigneeUserId is { } userId && !await _assignees.CanBeAssignedAsync(userId, workOrder.SiteId, cancellationToken))
        {
            return Invalid("assigneeUserId", ErrorCodes.WorkOrderInvalidAssignee,
                "That person cannot take maintenance work at this site.");
        }

        string? vendorName = null;
        ServiceLevelTarget? serviceLevel = null;
        if (request.VendorId is { } vendorId)
        {
            var check = await _vendors.CheckAssignableAsync(vendorId, now, cancellationToken);
            if (!check.Succeeded)
            {
                return Result<WorkOrderDetailResponse>.FailureFrom(check);
            }

            vendorName = check.Value;
            serviceLevel = await _vendors.FindServiceLevelAsync(vendorId, workOrder.SiteId, workOrder.Priority, now, cancellationToken);
        }

        // A contracted resolution time is the due date unless someone already set one:
        // the SLA is what the vendor is measured against.
        if (serviceLevel is not null && workOrder.DueAtUtc is null)
        {
            workOrder.DueAtUtc = now.AddMinutes(serviceLevel.ResolutionMinutes);
        }

        var previous = workOrder.AssignedToUserId;
        workOrder.AssignedToUserId = request.AssigneeUserId;
        workOrder.AssignedVendorId = request.VendorId;

        var note = AssignmentNote(request, vendorName);
        if (serviceLevel is not null)
        {
            note += $". SLA under {serviceLevel.ContractReference}: respond within {serviceLevel.ResponseMinutes} min, resolve within {serviceLevel.ResolutionMinutes} min";
        }

        _workOrders.AddLog(Log(workOrder, WorkOrderLogType.Assignment, now, l =>
            l.Notes = previous is null ? note : $"Reassigned. {note}"));

        return null;
    }

    private static string AssignmentNote(WorkOrderActionRequest request, string? vendorName)
    {
        var parts = new List<string>();
        if (vendorName is not null) parts.Add($"Vendor: {vendorName}");
        if (request.AssigneeUserId is not null) parts.Add("Technician assigned");
        if (!string.IsNullOrWhiteSpace(request.Notes)) parts.Add(request.Notes.Trim());
        return string.Join(". ", parts);
    }

    private async Task<bool> IsAssigneeOrSupervisorAsync(WorkOrder workOrder, CancellationToken cancellationToken)
    {
        if (_currentUser.HasPermission(Permissions.Maintenance.Assign))
        {
            return true;
        }

        if (workOrder.AssignedToUserId is { } assignee && assignee == _currentUser.UserId)
        {
            return true;
        }

        // A vendor user acts for their company on work assigned to it.
        return workOrder.AssignedVendorId is { } vendorId &&
               await _vendors.GetCallerVendorIdAsync(cancellationToken) == vendorId;
    }

    /// <summary>Logging time and parts, and ticking the checklist: the assignee's job, or a supervisor's.</summary>
    private async Task<bool> CanLogWorkAsync(WorkOrder workOrder, CancellationToken cancellationToken) =>
        _currentUser.HasPermission(Permissions.Maintenance.Assign) ||
        (_currentUser.HasPermission(Permissions.Maintenance.Complete) && await IsAssigneeOrSupervisorAsync(workOrder, cancellationToken));

    private async Task<IReadOnlyList<WorkOrderAction>> AvailableActionsAsync(WorkOrder workOrder, CancellationToken cancellationToken)
    {
        var available = new List<WorkOrderAction>();

        foreach (var action in Enum.GetValues<WorkOrderAction>())
        {
            if (!workOrder.CanApply(action) || !_currentUser.HasPermission(WorkOrder.RequiredPermissions[action]))
            {
                continue;
            }

            if (AssigneeActions.Contains(action) && !await IsAssigneeOrSupervisorAsync(workOrder, cancellationToken))
            {
                continue;
            }

            if (action == WorkOrderAction.Verify && workOrder.CompletedByUserId == _currentUser.UserId)
            {
                continue;
            }

            available.Add(action);
        }

        return available;
    }

    // -----------------------------------------------------------------
    // Helpers
    // -----------------------------------------------------------------

    /// <summary>
    /// The work order, if the caller may see it: at a site in their scope, or — for a
    /// vendor user — assigned to their vendor.
    /// </summary>
    private async Task<WorkOrder?> FindVisibleAsync(Guid id, CancellationToken cancellationToken)
    {
        var workOrder = await _workOrders.FindByIdAsync(id, cancellationToken);
        if (workOrder is null)
        {
            return null;
        }

        var vendorId = await _vendors.GetCallerVendorIdAsync(cancellationToken);
        if (vendorId is not null)
        {
            return workOrder.AssignedVendorId == vendorId ? workOrder : null;
        }

        var scope = await _scope.GetCurrentAsync(cancellationToken);
        return scope.Includes(workOrder.SiteId) ? workOrder : null;
    }

    private async Task<Result<WorkOrderDetailResponse>> DetailAsync(WorkOrder workOrder, CancellationToken cancellationToken)
    {
        var detail = await _workOrders.GetDetailAsync(workOrder.Id, _clock.UtcNow, cancellationToken);
        if (detail is null)
        {
            return NotFound();
        }

        return Result<WorkOrderDetailResponse>.Success(detail with
        {
            RequiresApproval = workOrder.Status == WorkOrderStatus.Draft && workOrder.NeedsApproval(_options.ApprovalThreshold),
            AvailableActions = await AvailableActionsAsync(workOrder, cancellationToken),
            CanLogWork = !workOrder.IsTerminal && await CanLogWorkAsync(workOrder, cancellationToken)
        });
    }

    private WorkOrderLog Log(WorkOrder workOrder, WorkOrderLogType type, DateTime now, Action<WorkOrderLog> configure)
    {
        var log = new WorkOrderLog
        {
            WorkOrderId = workOrder.Id,
            Type = type,
            CreatedAtUtc = now,
            CreatedByUserId = _currentUser.UserId,
            ActorEmail = _currentUser.Email
        };

        configure(log);
        return log;
    }

    private static Result<WorkOrderDetailResponse> NotFound() =>
        Result<WorkOrderDetailResponse>.NotFound(ErrorCodes.WorkOrderNotFound, "That work order does not exist.");

    private static Result<WorkOrderDetailResponse> Invalid(string field, string code, string message) =>
        Result<WorkOrderDetailResponse>.Invalid(code, message, new Dictionary<string, string[]> { [field] = new[] { message } });

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
