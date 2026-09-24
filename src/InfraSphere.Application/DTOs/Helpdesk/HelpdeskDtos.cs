using System.ComponentModel.DataAnnotations;
using InfraSphere.Application.Common;
using InfraSphere.Domain.Enums;

namespace InfraSphere.Application.DTOs.Helpdesk;

public sealed record ServiceRequestSummaryResponse
{
    public Guid Id { get; init; }

    public string Reference { get; init; } = string.Empty;

    public string Title { get; init; } = string.Empty;

    public ServiceRequestStatus Status { get; init; }

    public WorkOrderPriority Priority { get; init; }

    public string CategoryName { get; init; } = string.Empty;

    public Guid SiteId { get; init; }

    public string SiteCode { get; init; } = string.Empty;

    public string? LocationName { get; init; }

    public string? RequesterName { get; init; }

    public Guid? AssignedToUserId { get; init; }

    public string? AssignedToName { get; init; }

    public DateTime CreatedAtUtc { get; init; }

    public DateTime? ResolutionDueAtUtc { get; init; }

    public bool IsPaused { get; init; }

    public bool IsResponseBreached { get; init; }

    public bool IsResolutionBreached { get; init; }
}

public sealed record RequestCommentResponse
{
    public Guid Id { get; init; }

    public string? AuthorName { get; init; }

    public string? ActorEmail { get; init; }

    public string Body { get; init; } = string.Empty;

    public bool IsInternal { get; init; }

    /// <summary>Written by the person who raised the ticket, as opposed to the helpdesk.</summary>
    public bool FromRequester { get; init; }

    public DateTime CreatedAtUtc { get; init; }
}

public sealed record ServiceRequestDetailResponse
{
    public Guid Id { get; init; }

    public string Reference { get; init; } = string.Empty;

    public string Title { get; init; } = string.Empty;

    public string? Description { get; init; }

    public ServiceRequestStatus Status { get; init; }

    public WorkOrderPriority Priority { get; init; }

    public Guid CategoryId { get; init; }

    public string CategoryName { get; init; } = string.Empty;

    public Guid SiteId { get; init; }

    public string SiteCode { get; init; } = string.Empty;

    public string SiteName { get; init; } = string.Empty;

    public Guid? LocationId { get; init; }

    public string? LocationPath { get; init; }

    public Guid? AssetId { get; init; }

    public string? AssetTag { get; init; }

    public string? AssetName { get; init; }

    public Guid? RequesterUserId { get; init; }

    public string? RequesterName { get; init; }

    public string? RequesterEmail { get; init; }

    public Guid? AssignedToUserId { get; init; }

    public string? AssignedToName { get; init; }

    public int? ResponseTargetMinutes { get; init; }

    public int? ResolutionTargetMinutes { get; init; }

    public DateTime? ResponseDueAtUtc { get; init; }

    /// <summary>Moves out while the ticket is paused.</summary>
    public DateTime? ResolutionDueAtUtc { get; init; }

    public DateTime? FirstRespondedAtUtc { get; init; }

    public DateTime? ResolvedAtUtc { get; init; }

    public string? ResolutionNotes { get; init; }

    public DateTime? ClosedAtUtc { get; init; }

    public DateTime? CancelledAtUtc { get; init; }

    public int PausedMinutes { get; init; }

    public bool IsPaused { get; init; }

    /// <summary>SLA time used, with every pause taken out.</summary>
    public int ElapsedActiveMinutes { get; init; }

    public bool IsResponseBreached { get; init; }

    public bool IsResolutionBreached { get; init; }

    public Guid? WorkOrderId { get; init; }

    public string? WorkOrderReference { get; init; }

    public WorkOrderStatus? WorkOrderStatus { get; init; }

    public int? SatisfactionRating { get; init; }

    public string? SatisfactionComment { get; init; }

    public DateTime CreatedAtUtc { get; init; }

    public uint Version { get; init; }

    /// <summary>Internal notes are left out for anyone who is not on the helpdesk.</summary>
    public IReadOnlyList<RequestCommentResponse> Comments { get; init; } = Array.Empty<RequestCommentResponse>();

    public IReadOnlyList<ServiceRequestAction> AvailableActions { get; init; } = Array.Empty<ServiceRequestAction>();

    public bool CanComment { get; init; }

    public bool CanCommentInternally { get; init; }

    public bool CanRate { get; init; }

    public bool CanEscalate { get; init; }
}

public sealed record CreateServiceRequestRequest
{
    [Required, StringLength(200, MinimumLength = 3)]
    public string Title { get; init; } = string.Empty;

    [StringLength(4000)]
    public string? Description { get; init; }

    public Guid SiteId { get; init; }

    public Guid? LocationId { get; init; }

    public Guid? AssetId { get; init; }

    public Guid CategoryId { get; init; }

    /// <summary>Only the helpdesk sets a priority; for a requester the category's default applies.</summary>
    [EnumDataType(typeof(WorkOrderPriority))]
    public WorkOrderPriority? Priority { get; init; }
}

public sealed record ServiceRequestActionRequest
{
    /// <summary>Required to resolve, cancel or reopen.</summary>
    [StringLength(4000)]
    public string? Notes { get; init; }

    /// <summary>Assign only.</summary>
    public Guid? AssigneeUserId { get; init; }
}

public sealed record AddRequestCommentRequest
{
    [Required, StringLength(4000, MinimumLength = 1)]
    public string Body { get; init; } = string.Empty;

    /// <summary>Visible to the helpdesk only. Refused from a requester.</summary>
    public bool IsInternal { get; init; }
}

public sealed record RateServiceRequestRequest
{
    [Range(1, 5)]
    public int Rating { get; init; }

    [StringLength(2000)]
    public string? Comment { get; init; }
}

/// <summary>Raises a work order from a ticket. Fields left out are taken from the ticket.</summary>
public sealed record EscalateServiceRequestRequest
{
    [StringLength(200)]
    public string? Title { get; init; }

    [StringLength(4000)]
    public string? Description { get; init; }

    [EnumDataType(typeof(WorkOrderPriority))]
    public WorkOrderPriority? Priority { get; init; }
}

public sealed record ServiceRequestSearchQuery
{
    /// <summary>Matches title and the SR number.</summary>
    [StringLength(200)]
    public string? Search { get; init; }

    public Guid? SiteId { get; init; }

    [EnumDataType(typeof(ServiceRequestStatus))]
    public ServiceRequestStatus? Status { get; init; }

    [EnumDataType(typeof(WorkOrderPriority))]
    public WorkOrderPriority? Priority { get; init; }

    public Guid? CategoryId { get; init; }

    public bool AssignedToMe { get; init; }

    public bool Unassigned { get; init; }

    /// <summary>Only tickets past their resolution deadline, or past it when their pause began.</summary>
    public bool BreachedOnly { get; init; }

    public bool IncludeClosed { get; init; }

    [Range(1, int.MaxValue)]
    public int Page { get; init; } = 1;

    [Range(1, 200)]
    public int PageSize { get; init; } = 25;

    /// <summary>One of: number, createdAt, priority, status, resolutionDue. Defaults to number, newest first.</summary>
    [OneOf("number", "createdAt", "priority", "status", "resolutionDue")]
    public string? SortBy { get; init; }

    public bool SortDescending { get; init; }
}

public sealed record ServiceRequestSearchCriteria
{
    public required ServiceRequestSearchQuery Query { get; init; }

    public required SiteScope Scope { get; init; }

    /// <summary>Set for a requester: their own tickets only, at any site.</summary>
    public Guid? RequesterUserId { get; init; }

    public Guid? AssignedToUserId { get; init; }

    public required DateTime UtcNow { get; init; }
}

public sealed record RequestCategoryResponse
{
    public Guid Id { get; init; }

    public string Code { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string? Description { get; init; }

    public WorkOrderPriority DefaultPriority { get; init; }

    public bool IsActive { get; init; }
}

public sealed record RequestCategoryRequest
{
    [Required, StringLength(32, MinimumLength = 1)]
    [RegularExpression("^[A-Za-z0-9][A-Za-z0-9_.-]*$", ErrorMessage = "Code may contain only letters, digits, '-', '_' and '.'.")]
    public string Code { get; init; } = string.Empty;

    [Required, StringLength(150, MinimumLength = 1)]
    public string Name { get; init; } = string.Empty;

    [StringLength(400)]
    public string? Description { get; init; }

    [EnumDataType(typeof(WorkOrderPriority))]
    public WorkOrderPriority DefaultPriority { get; init; } = WorkOrderPriority.Medium;

    public bool IsActive { get; init; } = true;
}

public sealed record SlaPolicyResponse
{
    public Guid Id { get; init; }

    public Guid? CategoryId { get; init; }

    public string? CategoryName { get; init; }

    public WorkOrderPriority Priority { get; init; }

    public int ResponseMinutes { get; init; }

    public int ResolutionMinutes { get; init; }
}

public sealed record SlaPolicyRequest
{
    /// <summary>Null for the estate-wide default at this priority.</summary>
    public Guid? CategoryId { get; init; }

    [EnumDataType(typeof(WorkOrderPriority))]
    public WorkOrderPriority Priority { get; init; }

    [Range(1, 525600)]
    public int ResponseMinutes { get; init; }

    [Range(1, 525600)]
    public int ResolutionMinutes { get; init; }
}

public sealed record HelpdeskSiteResponse
{
    public Guid Id { get; init; }

    public string Code { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;
}
