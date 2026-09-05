using InfraSphere.Domain.Common;
using InfraSphere.Domain.Constants;
using InfraSphere.Domain.Enums;

namespace InfraSphere.Domain.Entities;

/// <summary>
/// One piece of maintenance work: reactive, planned, corrective or an inspection.
/// </summary>
/// <remarks>
/// The status is never assigned directly. Every move goes through <see cref="Apply"/>,
/// which consults <see cref="Transitions"/> — the whole state machine in one table — and
/// stamps the matching timestamp. That is the decision the module analysis calls the most
/// valuable in Sprint 3: the rules are data, readable in one place, rather than checks
/// scattered through a service.
/// </remarks>
public class WorkOrder : AuditableEntity
{
    public const string InvalidTransitionCode = "work_order.invalid_transition";

    /// <summary>
    /// Every allowed move: from this status, this action, to that status. Anything not
    /// listed is refused. Reassignment keeps an active job in its current status.
    /// </summary>
    public static IReadOnlyDictionary<(WorkOrderStatus From, WorkOrderAction Action), WorkOrderStatus> Transitions { get; } =
        new Dictionary<(WorkOrderStatus, WorkOrderAction), WorkOrderStatus>
        {
            [(WorkOrderStatus.Draft, WorkOrderAction.Approve)] = WorkOrderStatus.Approved,
            [(WorkOrderStatus.Draft, WorkOrderAction.Reject)] = WorkOrderStatus.Cancelled,
            [(WorkOrderStatus.Draft, WorkOrderAction.Assign)] = WorkOrderStatus.Assigned,
            [(WorkOrderStatus.Draft, WorkOrderAction.Cancel)] = WorkOrderStatus.Cancelled,

            [(WorkOrderStatus.Approved, WorkOrderAction.Assign)] = WorkOrderStatus.Assigned,
            [(WorkOrderStatus.Approved, WorkOrderAction.Cancel)] = WorkOrderStatus.Cancelled,

            [(WorkOrderStatus.Assigned, WorkOrderAction.Assign)] = WorkOrderStatus.Assigned,
            [(WorkOrderStatus.Assigned, WorkOrderAction.Start)] = WorkOrderStatus.InProgress,
            [(WorkOrderStatus.Assigned, WorkOrderAction.Cancel)] = WorkOrderStatus.Cancelled,

            [(WorkOrderStatus.InProgress, WorkOrderAction.Assign)] = WorkOrderStatus.InProgress,
            [(WorkOrderStatus.InProgress, WorkOrderAction.Hold)] = WorkOrderStatus.OnHold,
            [(WorkOrderStatus.InProgress, WorkOrderAction.Complete)] = WorkOrderStatus.Completed,
            [(WorkOrderStatus.InProgress, WorkOrderAction.Cancel)] = WorkOrderStatus.Cancelled,

            [(WorkOrderStatus.OnHold, WorkOrderAction.Assign)] = WorkOrderStatus.OnHold,
            [(WorkOrderStatus.OnHold, WorkOrderAction.Resume)] = WorkOrderStatus.InProgress,
            [(WorkOrderStatus.OnHold, WorkOrderAction.Cancel)] = WorkOrderStatus.Cancelled,

            [(WorkOrderStatus.Completed, WorkOrderAction.Verify)] = WorkOrderStatus.Verified,
            [(WorkOrderStatus.Completed, WorkOrderAction.Reopen)] = WorkOrderStatus.InProgress,

            [(WorkOrderStatus.Verified, WorkOrderAction.Close)] = WorkOrderStatus.Closed
        };

    /// <summary>
    /// The permission each action needs. <c>complete</c> and <c>approve</c> are distinct on
    /// purpose: the person who did the work is not the person who signs it off.
    /// </summary>
    public static IReadOnlyDictionary<WorkOrderAction, string> RequiredPermissions { get; } =
        new Dictionary<WorkOrderAction, string>
        {
            [WorkOrderAction.Approve] = Permissions.Maintenance.Approve,
            [WorkOrderAction.Reject] = Permissions.Maintenance.Approve,
            [WorkOrderAction.Verify] = Permissions.Maintenance.Approve,
            [WorkOrderAction.Reopen] = Permissions.Maintenance.Approve,
            [WorkOrderAction.Close] = Permissions.Maintenance.Approve,
            [WorkOrderAction.Assign] = Permissions.Maintenance.Assign,
            [WorkOrderAction.Cancel] = Permissions.Maintenance.Assign,
            [WorkOrderAction.Start] = Permissions.Maintenance.Complete,
            [WorkOrderAction.Hold] = Permissions.Maintenance.Complete,
            [WorkOrderAction.Resume] = Permissions.Maintenance.Complete,
            [WorkOrderAction.Complete] = Permissions.Maintenance.Complete
        };

    public Guid Id { get; set; }

    /// <summary>Sequential, estate-wide, assigned by the database. Shown as WO-000123.</summary>
    public long Number { get; set; }

    public WorkOrderType Type { get; set; }

    public WorkOrderPriority Priority { get; set; } = WorkOrderPriority.Medium;

    public WorkOrderStatus Status { get; private set; } = WorkOrderStatus.Draft;

    public string Title { get; set; } = string.Empty;

    public string? Description { get; set; }

    /// <summary>Decides who can see the work order, exactly as on an asset.</summary>
    public Guid SiteId { get; set; }

    public Site Site { get; set; } = null!;

    public Guid? AssetId { get; set; }

    public Asset? Asset { get; set; }

    public Guid? LocationId { get; set; }

    public Location? Location { get; set; }

    public Guid? RequestedByUserId { get; set; }

    public User? RequestedByUser { get; set; }

    public Guid? AssignedToUserId { get; set; }

    public User? AssignedToUser { get; set; }

    /// <summary>The contractor doing the work, when it is not done in-house.</summary>
    public Guid? AssignedVendorId { get; set; }

    public Vendor? AssignedVendor { get; set; }

    public DateTime? DueAtUtc { get; set; }

    public decimal? EstimatedCost { get; set; }

    public string? CurrencyCode { get; set; }

    public Guid? MaintenancePlanId { get; set; }

    public MaintenancePlan? MaintenancePlan { get; set; }

    /// <summary>
    /// The due date this work order was generated for. With the plan and asset, unique:
    /// running the scheduler twice cannot raise the same job twice.
    /// </summary>
    public DateOnly? PlannedFor { get; set; }

    /// <summary>The helpdesk ticket this work was raised from, if any.</summary>
    public Guid? ServiceRequestId { get; set; }

    public DateTime? ApprovedAtUtc { get; private set; }

    public Guid? ApprovedByUserId { get; private set; }

    public DateTime? AssignedAtUtc { get; private set; }

    public DateTime? StartedAtUtc { get; private set; }

    public DateTime? CompletedAtUtc { get; private set; }

    public Guid? CompletedByUserId { get; private set; }

    public string? CompletionNotes { get; set; }

    public DateTime? VerifiedAtUtc { get; private set; }

    public Guid? VerifiedByUserId { get; private set; }

    public DateTime? ClosedAtUtc { get; private set; }

    public DateTime? CancelledAtUtc { get; private set; }

    public string? CancellationReason { get; private set; }

    public uint Version { get; set; }

    public ICollection<WorkOrderTask> Tasks { get; set; } = new List<WorkOrderTask>();

    public ICollection<WorkOrderLog> Logs { get; set; } = new List<WorkOrderLog>();

    public ICollection<WorkOrderApproval> Approvals { get; set; } = new List<WorkOrderApproval>();

    public string Reference => FormatNumber(Number);

    /// <summary>No further action is possible.</summary>
    public bool IsTerminal => Status is WorkOrderStatus.Closed or WorkOrderStatus.Cancelled;

    /// <summary>The descriptive fields may still be edited: nobody has started on it.</summary>
    public bool IsEditable => Status is WorkOrderStatus.Draft or WorkOrderStatus.Approved;

    /// <summary>Work is under way or waiting to be: someone is responsible for it now.</summary>
    public bool IsOpen => Status is WorkOrderStatus.Assigned or WorkOrderStatus.InProgress or WorkOrderStatus.OnHold;

    public static string FormatNumber(long number) => $"WO-{number:000000}";

    /// <summary>
    /// Whether the estimate is above what may be committed without sign-off. Above it, a
    /// draft must be approved before anyone is assigned.
    /// </summary>
    public bool NeedsApproval(decimal threshold) =>
        ApprovedAtUtc is null && EstimatedCost is { } cost && cost > threshold;

    public bool CanApply(WorkOrderAction action) => Transitions.ContainsKey((Status, action));

    /// <summary>The status <paramref name="action"/> would lead to, or null when it is not allowed now.</summary>
    public WorkOrderStatus? Target(WorkOrderAction action) =>
        Transitions.TryGetValue((Status, action), out var target) ? target : null;

    /// <summary>
    /// Moves the work order and stamps when and by whom. The only way the status changes.
    /// </summary>
    /// <returns>The status before the move.</returns>
    /// <exception cref="DomainException">The action is not allowed from the current status.</exception>
    public WorkOrderStatus Apply(WorkOrderAction action, DateTime utcNow, Guid? actorUserId, string? reason = null)
    {
        if (!Transitions.TryGetValue((Status, action), out var target))
        {
            throw new DomainException(InvalidTransitionCode, $"A work order that is {Status} cannot be {Describe(action)}.");
        }

        var from = Status;
        Status = target;

        switch (action)
        {
            case WorkOrderAction.Approve:
                ApprovedAtUtc = utcNow;
                ApprovedByUserId = actorUserId;
                break;
            case WorkOrderAction.Assign:
                AssignedAtUtc = utcNow;
                break;
            case WorkOrderAction.Start:
                StartedAtUtc ??= utcNow;
                break;
            case WorkOrderAction.Complete:
                CompletedAtUtc = utcNow;
                CompletedByUserId = actorUserId;
                break;
            case WorkOrderAction.Reopen:
                CompletedAtUtc = null;
                CompletedByUserId = null;
                break;
            case WorkOrderAction.Verify:
                VerifiedAtUtc = utcNow;
                VerifiedByUserId = actorUserId;
                break;
            case WorkOrderAction.Close:
                ClosedAtUtc = utcNow;
                break;
            case WorkOrderAction.Cancel:
            case WorkOrderAction.Reject:
                CancelledAtUtc = utcNow;
                CancellationReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
                break;
        }

        return from;
    }

    /// <summary>
    /// Creates a work order already approved — the plan that raised it was the approval.
    /// Used by planned maintenance generation only.
    /// </summary>
    public void MarkPreApproved(DateTime utcNow)
    {
        if (Status != WorkOrderStatus.Draft)
        {
            throw new DomainException(InvalidTransitionCode, "Only a new work order can be created approved.");
        }

        Status = WorkOrderStatus.Approved;
        ApprovedAtUtc = utcNow;
    }

    public static string Describe(WorkOrderAction action) => action switch
    {
        WorkOrderAction.Approve => "approved",
        WorkOrderAction.Reject => "rejected",
        WorkOrderAction.Assign => "assigned",
        WorkOrderAction.Start => "started",
        WorkOrderAction.Hold => "put on hold",
        WorkOrderAction.Resume => "resumed",
        WorkOrderAction.Complete => "completed",
        WorkOrderAction.Verify => "verified",
        WorkOrderAction.Reopen => "reopened",
        WorkOrderAction.Close => "closed",
        WorkOrderAction.Cancel => "cancelled",
        _ => action.ToString().ToLowerInvariant()
    };
}

/// <summary>A checklist item on a work order, copied from the plan's tasks when it was raised.</summary>
public class WorkOrderTask
{
    public Guid Id { get; set; }

    public Guid WorkOrderId { get; set; }

    public WorkOrder WorkOrder { get; set; } = null!;

    public int Sequence { get; set; }

    public string Description { get; set; } = string.Empty;

    public bool IsDone { get; set; }

    public DateTime? DoneAtUtc { get; set; }

    public Guid? DoneByUserId { get; set; }
}

/// <summary>
/// One entry on a work order's log: a note, time spent, a part used, or a status change.
/// Append-only. Status changes are written by the service as the transition happens, so
/// the log is also the work order's history.
/// </summary>
public class WorkOrderLog
{
    public long Id { get; set; }

    public Guid WorkOrderId { get; set; }

    public WorkOrder WorkOrder { get; set; } = null!;

    public WorkOrderLogType Type { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public Guid? CreatedByUserId { get; set; }

    public User? CreatedByUser { get; set; }

    public string? ActorEmail { get; set; }

    public string? Notes { get; set; }

    public int? LabourMinutes { get; set; }

    public string? PartDescription { get; set; }

    public decimal? Quantity { get; set; }

    public decimal? UnitCost { get; set; }

    /// <summary>What this entry adds to the actual cost. Parts: quantity × unit cost.</summary>
    public decimal? Cost { get; set; }

    public WorkOrderStatus? FromStatus { get; set; }

    public WorkOrderStatus? ToStatus { get; set; }
}

/// <summary>A sign-off decision on a work order's estimated cost.</summary>
public class WorkOrderApproval
{
    public Guid Id { get; set; }

    public Guid WorkOrderId { get; set; }

    public WorkOrder WorkOrder { get; set; } = null!;

    public ApprovalDecision Decision { get; set; }

    public decimal? Amount { get; set; }

    public string? Notes { get; set; }

    public Guid? DecidedByUserId { get; set; }

    public User? DecidedByUser { get; set; }

    public string? ActorEmail { get; set; }

    public DateTime DecidedAtUtc { get; set; }
}

/// <summary>
/// A planned preventive maintenance schedule: "service every chiller at Phoenix every
/// three months". Targets one asset, or every in-service asset of a category at a site.
/// </summary>
public class MaintenancePlan : AuditableEntity
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? Instructions { get; set; }

    public Guid SiteId { get; set; }

    public Site Site { get; set; } = null!;

    /// <summary>Set for a plan against one asset. Exactly one of this and <see cref="CategoryId"/>.</summary>
    public Guid? AssetId { get; set; }

    public Asset? Asset { get; set; }

    /// <summary>Set for a plan against every in-service asset of the category at the site, sub-categories included.</summary>
    public Guid? CategoryId { get; set; }

    public AssetCategory? Category { get; set; }

    public RecurrenceUnit IntervalUnit { get; set; }

    public int IntervalValue { get; set; } = 1;

    /// <summary>The next date a job falls due, in site-local time.</summary>
    public DateOnly NextDueOn { get; set; }

    /// <summary>How many days before the due date the work order is raised.</summary>
    public int LeadDays { get; set; }

    public WorkOrderPriority Priority { get; set; } = WorkOrderPriority.Medium;

    public int? EstimatedMinutes { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime? LastGeneratedAtUtc { get; set; }

    public ICollection<MaintenanceTask> Tasks { get; set; } = new List<MaintenanceTask>();

    /// <summary>The due date after <paramref name="from"/>, one interval on.</summary>
    public DateOnly Advance(DateOnly from) => IntervalUnit switch
    {
        RecurrenceUnit.Day => from.AddDays(IntervalValue),
        RecurrenceUnit.Week => from.AddDays(7 * IntervalValue),
        RecurrenceUnit.Month => from.AddMonths(IntervalValue),
        RecurrenceUnit.Year => from.AddYears(IntervalValue),
        _ => throw new ArgumentOutOfRangeException(nameof(IntervalUnit), IntervalUnit, null)
    };
}

/// <summary>A checklist item on a maintenance plan.</summary>
public class MaintenanceTask
{
    public Guid Id { get; set; }

    public Guid MaintenancePlanId { get; set; }

    public MaintenancePlan MaintenancePlan { get; set; } = null!;

    public int Sequence { get; set; }

    public string Description { get; set; } = string.Empty;
}
