using System.ComponentModel.DataAnnotations;
using InfraSphere.Application.Common;
using InfraSphere.Domain.Enums;

namespace InfraSphere.Application.DTOs.Maintenance;

// -----------------------------------------------------------------------------
// Work orders
// -----------------------------------------------------------------------------

public sealed record WorkOrderSummaryResponse
{
    public Guid Id { get; init; }

    public string Reference { get; init; } = string.Empty;

    public string Title { get; init; } = string.Empty;

    public WorkOrderType Type { get; init; }

    public WorkOrderPriority Priority { get; init; }

    public WorkOrderStatus Status { get; init; }

    public Guid SiteId { get; init; }

    public string SiteCode { get; init; } = string.Empty;

    public Guid? AssetId { get; init; }

    public string? AssetTag { get; init; }

    public string? AssetName { get; init; }

    public string? LocationName { get; init; }

    public Guid? AssignedToUserId { get; init; }

    public string? AssignedToName { get; init; }

    public Guid? AssignedVendorId { get; init; }

    public string? AssignedVendorName { get; init; }

    public DateTime? DueAtUtc { get; init; }

    public bool IsOverdue { get; init; }

    public DateTime CreatedAtUtc { get; init; }
}

public sealed record WorkOrderTaskResponse
{
    public Guid Id { get; init; }

    public int Sequence { get; init; }

    public string Description { get; init; } = string.Empty;

    public bool IsDone { get; init; }

    public DateTime? DoneAtUtc { get; init; }
}

public sealed record WorkOrderLogResponse
{
    public long Id { get; init; }

    public WorkOrderLogType Type { get; init; }

    public DateTime CreatedAtUtc { get; init; }

    public string? ActorEmail { get; init; }

    public string? Notes { get; init; }

    public int? LabourMinutes { get; init; }

    public string? PartDescription { get; init; }

    public decimal? Quantity { get; init; }

    public decimal? UnitCost { get; init; }

    public decimal? Cost { get; init; }

    public WorkOrderStatus? FromStatus { get; init; }

    public WorkOrderStatus? ToStatus { get; init; }
}

public sealed record WorkOrderApprovalResponse
{
    public Guid Id { get; init; }

    public ApprovalDecision Decision { get; init; }

    public decimal? Amount { get; init; }

    public string? Notes { get; init; }

    public string? ActorEmail { get; init; }

    public DateTime DecidedAtUtc { get; init; }
}

public sealed record WorkOrderDetailResponse
{
    public Guid Id { get; init; }

    public string Reference { get; init; } = string.Empty;

    public string Title { get; init; } = string.Empty;

    public string? Description { get; init; }

    public WorkOrderType Type { get; init; }

    public WorkOrderPriority Priority { get; init; }

    public WorkOrderStatus Status { get; init; }

    public Guid SiteId { get; init; }

    public string SiteCode { get; init; } = string.Empty;

    public string SiteName { get; init; } = string.Empty;

    public Guid? AssetId { get; init; }

    public string? AssetTag { get; init; }

    public string? AssetName { get; init; }

    public Guid? LocationId { get; init; }

    public string? LocationPath { get; init; }

    public Guid? RequestedByUserId { get; init; }

    public string? RequestedByName { get; init; }

    public Guid? AssignedToUserId { get; init; }

    public string? AssignedToName { get; init; }

    public Guid? AssignedVendorId { get; init; }

    public string? AssignedVendorName { get; init; }

    public DateTime? DueAtUtc { get; init; }

    public bool IsOverdue { get; init; }

    public decimal? EstimatedCost { get; init; }

    public string? CurrencyCode { get; init; }

    /// <summary>Sum of the cost on every log entry.</summary>
    public decimal ActualCost { get; init; }

    public int LabourMinutes { get; init; }

    public Guid? MaintenancePlanId { get; init; }

    public string? MaintenancePlanName { get; init; }

    public DateOnly? PlannedFor { get; init; }

    public Guid? ServiceRequestId { get; init; }

    public DateTime? ApprovedAtUtc { get; init; }

    public DateTime? AssignedAtUtc { get; init; }

    public DateTime? StartedAtUtc { get; init; }

    public DateTime? CompletedAtUtc { get; init; }

    public Guid? CompletedByUserId { get; init; }

    public string? CompletionNotes { get; init; }

    public DateTime? VerifiedAtUtc { get; init; }

    public DateTime? ClosedAtUtc { get; init; }

    public DateTime? CancelledAtUtc { get; init; }

    public string? CancellationReason { get; init; }

    public bool RequiresApproval { get; init; }

    public DateTime CreatedAtUtc { get; init; }

    public DateTime? UpdatedAtUtc { get; init; }

    public uint Version { get; init; }

    public IReadOnlyList<WorkOrderTaskResponse> Tasks { get; init; } = Array.Empty<WorkOrderTaskResponse>();

    public IReadOnlyList<WorkOrderLogResponse> Logs { get; init; } = Array.Empty<WorkOrderLogResponse>();

    public IReadOnlyList<WorkOrderApprovalResponse> Approvals { get; init; } = Array.Empty<WorkOrderApprovalResponse>();

    /// <summary>
    /// What the caller may do next, worked out by the same rules the endpoints enforce.
    /// The interface offers these buttons and no others.
    /// </summary>
    public IReadOnlyList<WorkOrderAction> AvailableActions { get; init; } = Array.Empty<WorkOrderAction>();

    /// <summary>Whether the caller may add log entries and tick off tasks.</summary>
    public bool CanLogWork { get; init; }
}

public sealed record CreateWorkOrderRequest
{
    [Required, StringLength(200, MinimumLength = 1)]
    public string Title { get; init; } = string.Empty;

    [StringLength(4000)]
    public string? Description { get; init; }

    /// <summary>Reactive, Corrective or Inspection. Preventive work is raised by plans.</summary>
    [EnumDataType(typeof(WorkOrderType))]
    public WorkOrderType Type { get; init; } = WorkOrderType.Reactive;

    [EnumDataType(typeof(WorkOrderPriority))]
    public WorkOrderPriority Priority { get; init; } = WorkOrderPriority.Medium;

    public Guid SiteId { get; init; }

    /// <summary>Must be at <see cref="SiteId"/> and in service.</summary>
    public Guid? AssetId { get; init; }

    /// <summary>Defaults to the asset's location.</summary>
    public Guid? LocationId { get; init; }

    public DateTime? DueAtUtc { get; init; }

    [Range(typeof(decimal), "0", "9999999999999999")]
    public decimal? EstimatedCost { get; init; }

    [RegularExpression("^[A-Za-z]{3}$", ErrorMessage = "Currency code must be a three-letter ISO 4217 code.")]
    public string? CurrencyCode { get; init; }

    /// <summary>Set when the work order is raised from a helpdesk ticket.</summary>
    public Guid? ServiceRequestId { get; init; }
}

/// <summary>The fields that stay editable until work starts. Cost is fixed once approved.</summary>
public sealed record UpdateWorkOrderRequest
{
    [Required, StringLength(200, MinimumLength = 1)]
    public string Title { get; init; } = string.Empty;

    [StringLength(4000)]
    public string? Description { get; init; }

    [EnumDataType(typeof(WorkOrderPriority))]
    public WorkOrderPriority Priority { get; init; }

    public DateTime? DueAtUtc { get; init; }

    [Range(typeof(decimal), "0", "9999999999999999")]
    public decimal? EstimatedCost { get; init; }

    [RegularExpression("^[A-Za-z]{3}$", ErrorMessage = "Currency code must be a three-letter ISO 4217 code.")]
    public string? CurrencyCode { get; init; }

    [Required]
    public uint? Version { get; init; }
}

/// <summary>The body every transition endpoint takes. Which fields matter depends on the action.</summary>
public sealed record WorkOrderActionRequest
{
    /// <summary>Required to put on hold, cancel, reject or reopen. Optional otherwise.</summary>
    [StringLength(2000)]
    public string? Notes { get; init; }

    /// <summary>Assign only: the technician taking the job.</summary>
    public Guid? AssigneeUserId { get; init; }

    /// <summary>Assign only: the contractor taking the job, instead of or as well as a person.</summary>
    public Guid? VendorId { get; init; }
}

public sealed record AddWorkOrderLogRequest
{
    /// <summary>Note, Labour or Part.</summary>
    [EnumDataType(typeof(WorkOrderLogType))]
    public WorkOrderLogType Type { get; init; } = WorkOrderLogType.Note;

    [StringLength(4000)]
    public string? Notes { get; init; }

    [Range(1, 10080)]
    public int? LabourMinutes { get; init; }

    [StringLength(200)]
    public string? PartDescription { get; init; }

    [Range(typeof(decimal), "0.001", "1000000")]
    public decimal? Quantity { get; init; }

    [Range(typeof(decimal), "0", "100000000")]
    public decimal? UnitCost { get; init; }

    /// <summary>A cost for labour or a note, e.g. a call-out charge. Parts compute their own.</summary>
    [Range(typeof(decimal), "0", "100000000")]
    public decimal? Cost { get; init; }
}

public sealed record UpdateWorkOrderTaskRequest
{
    public bool IsDone { get; init; }
}

public sealed record WorkOrderSearchQuery
{
    /// <summary>Matches title, description and the WO number.</summary>
    [StringLength(200)]
    public string? Search { get; init; }

    public Guid? SiteId { get; init; }

    public Guid? AssetId { get; init; }

    [EnumDataType(typeof(WorkOrderStatus))]
    public WorkOrderStatus? Status { get; init; }

    [EnumDataType(typeof(WorkOrderPriority))]
    public WorkOrderPriority? Priority { get; init; }

    [EnumDataType(typeof(WorkOrderType))]
    public WorkOrderType? Type { get; init; }

    public Guid? AssignedToUserId { get; init; }

    /// <summary>Only work assigned to the caller.</summary>
    public bool AssignedToMe { get; init; }

    /// <summary>Only open work past its due date.</summary>
    public bool OverdueOnly { get; init; }

    /// <summary>Closed and cancelled work is left out unless asked for, or unless <see cref="Status"/> names it.</summary>
    public bool IncludeClosed { get; init; }

    [Range(1, int.MaxValue)]
    public int Page { get; init; } = 1;

    [Range(1, 200)]
    public int PageSize { get; init; } = 25;

    /// <summary>One of: number, dueAt, priority, status, createdAt. Defaults to number, newest first.</summary>
    [OneOf("number", "dueAt", "priority", "status", "createdAt")]
    public string? SortBy { get; init; }

    public bool SortDescending { get; init; }
}

public sealed record WorkOrderSearchCriteria
{
    public required WorkOrderSearchQuery Query { get; init; }

    public required SiteScope Scope { get; init; }

    /// <summary>Set for a vendor user: only work assigned to their vendor.</summary>
    public Guid? VendorId { get; init; }

    public Guid? AssignedToUserId { get; init; }

    public required DateTime UtcNow { get; init; }
}

public sealed record AssigneeResponse
{
    public Guid Id { get; init; }

    public string FullName { get; init; } = string.Empty;

    public string Email { get; init; } = string.Empty;

    public string? JobTitle { get; init; }

    public int OpenWorkOrders { get; init; }
}

// -----------------------------------------------------------------------------
// Maintenance plans
// -----------------------------------------------------------------------------

public sealed record MaintenancePlanResponse
{
    public Guid Id { get; init; }

    public string Name { get; init; } = string.Empty;

    public string? Instructions { get; init; }

    public Guid SiteId { get; init; }

    public string SiteCode { get; init; } = string.Empty;

    public Guid? AssetId { get; init; }

    public string? AssetTag { get; init; }

    public Guid? CategoryId { get; init; }

    public string? CategoryName { get; init; }

    public RecurrenceUnit IntervalUnit { get; init; }

    public int IntervalValue { get; init; }

    public DateOnly NextDueOn { get; init; }

    public int LeadDays { get; init; }

    public WorkOrderPriority Priority { get; init; }

    public int? EstimatedMinutes { get; init; }

    public bool IsActive { get; init; }

    public DateTime? LastGeneratedAtUtc { get; init; }

    public IReadOnlyList<string> Tasks { get; init; } = Array.Empty<string>();
}

public abstract record MaintenancePlanFieldsRequest
{
    [Required, StringLength(200, MinimumLength = 1)]
    public string Name { get; init; } = string.Empty;

    [StringLength(4000)]
    public string? Instructions { get; init; }

    [EnumDataType(typeof(RecurrenceUnit))]
    public RecurrenceUnit IntervalUnit { get; init; } = RecurrenceUnit.Month;

    [Range(1, 366)]
    public int IntervalValue { get; init; } = 1;

    /// <summary>The first (or next) date a job falls due, site-local.</summary>
    public DateOnly NextDueOn { get; init; }

    [Range(0, 90)]
    public int LeadDays { get; init; } = 7;

    [EnumDataType(typeof(WorkOrderPriority))]
    public WorkOrderPriority Priority { get; init; } = WorkOrderPriority.Medium;

    [Range(1, 10080)]
    public int? EstimatedMinutes { get; init; }

    /// <summary>The checklist, in order. Replaces the plan's tasks.</summary>
    [StringItems(maxItems: 100, maxItemLength: 500)]
    public IReadOnlyList<string> Tasks { get; init; } = Array.Empty<string>();
}

public sealed record CreateMaintenancePlanRequest : MaintenancePlanFieldsRequest
{
    public Guid SiteId { get; init; }

    /// <summary>One asset. Exactly one of this and <see cref="CategoryId"/>.</summary>
    public Guid? AssetId { get; init; }

    /// <summary>Every in-service asset of this category (and sub-categories) at the site.</summary>
    public Guid? CategoryId { get; init; }
}

public sealed record UpdateMaintenancePlanRequest : MaintenancePlanFieldsRequest
{
    public bool IsActive { get; init; } = true;
}

public sealed record PpmGenerationResponse
{
    public int PlansProcessed { get; init; }

    public int WorkOrdersCreated { get; init; }

    /// <summary>Due dates that had already passed and were rolled over without a job.</summary>
    public int DueDatesSkipped { get; init; }
}
