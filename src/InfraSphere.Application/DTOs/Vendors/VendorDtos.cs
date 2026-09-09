using System.ComponentModel.DataAnnotations;
using InfraSphere.Application.Common;
using InfraSphere.Domain.Enums;

namespace InfraSphere.Application.DTOs.Vendors;

/// <summary>How a vendor's insurance stands today. Worked out from the expiry date, never stored.</summary>
public enum InsuranceStanding
{
    Missing = 0,
    Valid = 1,

    /// <summary>Lapses within 30 days.</summary>
    ExpiringSoon = 2,

    Expired = 3
}

public sealed record VendorSummaryResponse
{
    public Guid Id { get; init; }

    public string Code { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string? Trade { get; init; }

    public VendorStatus Status { get; init; }

    public string? Email { get; init; }

    public string? Phone { get; init; }

    public DateOnly? InsuranceExpiresOn { get; init; }

    public InsuranceStanding Insurance { get; init; }

    public int ActiveContracts { get; init; }

    public int OpenWorkOrders { get; init; }

    public decimal? LatestOverallScore { get; init; }
}

public sealed record VendorContactResponse
{
    public Guid Id { get; init; }

    public string Name { get; init; } = string.Empty;

    public string? Email { get; init; }

    public string? Phone { get; init; }

    public string? JobTitle { get; init; }

    public bool IsPrimary { get; init; }

    public Guid? UserId { get; init; }

    public string? UserEmail { get; init; }
}

public sealed record ServiceLevelResponse
{
    public WorkOrderPriority Priority { get; init; }

    public int ResponseMinutes { get; init; }

    public int ResolutionMinutes { get; init; }
}

public sealed record ContractResponse
{
    public Guid Id { get; init; }

    public Guid VendorId { get; init; }

    public string VendorName { get; init; } = string.Empty;

    public string Reference { get; init; } = string.Empty;

    public string Title { get; init; } = string.Empty;

    public string? Scope { get; init; }

    public Guid? SiteId { get; init; }

    public string? SiteCode { get; init; }

    public DateOnly StartsOn { get; init; }

    public DateOnly EndsOn { get; init; }

    public int RenewalNoticeDays { get; init; }

    public decimal? Value { get; init; }

    public string? CurrencyCode { get; init; }

    public ContractStatus Status { get; init; }

    /// <summary>Active and inside its renewal notice period: someone needs to decide.</summary>
    public bool RenewalDue { get; init; }

    public DateTime? TerminatedAtUtc { get; init; }

    public string? TerminationReason { get; init; }

    public IReadOnlyList<ServiceLevelResponse> ServiceLevels { get; init; } = Array.Empty<ServiceLevelResponse>();
}

public sealed record VendorEvaluationResponse
{
    public Guid Id { get; init; }

    public DateOnly PeriodStart { get; init; }

    public DateOnly PeriodEnd { get; init; }

    public int QualityScore { get; init; }

    public int TimelinessScore { get; init; }

    public int CostScore { get; init; }

    public int SafetyScore { get; init; }

    public decimal OverallScore { get; init; }

    public string? Comments { get; init; }

    public int WorkOrdersCompleted { get; init; }

    public int WorkOrdersOnTime { get; init; }

    public string? ActorEmail { get; init; }

    public DateTime EvaluatedAtUtc { get; init; }
}

public sealed record VendorDetailResponse
{
    public Guid Id { get; init; }

    public string Code { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string? Trade { get; init; }

    public VendorStatus Status { get; init; }

    public string? Email { get; init; }

    public string? Phone { get; init; }

    public string? Website { get; init; }

    public string? AddressLine1 { get; init; }

    public string? City { get; init; }

    public string? Country { get; init; }

    public string? TaxNumber { get; init; }

    public string? InsuranceProvider { get; init; }

    public string? InsurancePolicyNumber { get; init; }

    public DateOnly? InsuranceExpiresOn { get; init; }

    public InsuranceStanding Insurance { get; init; }

    public string? Notes { get; init; }

    /// <summary>Whether work may be assigned today. When not, <see cref="CannotTakeWorkReason"/> says why.</summary>
    public bool CanTakeWork { get; init; }

    public string? CannotTakeWorkReason { get; init; }

    public DateTime CreatedAtUtc { get; init; }

    public DateTime? UpdatedAtUtc { get; init; }

    public IReadOnlyList<VendorContactResponse> Contacts { get; init; } = Array.Empty<VendorContactResponse>();

    public IReadOnlyList<ContractResponse> Contracts { get; init; } = Array.Empty<ContractResponse>();

    public IReadOnlyList<VendorEvaluationResponse> Evaluations { get; init; } = Array.Empty<VendorEvaluationResponse>();
}

public abstract record VendorFieldsRequest
{
    [Required, StringLength(200, MinimumLength = 1)]
    public string Name { get; init; } = string.Empty;

    [StringLength(100)]
    public string? Trade { get; init; }

    [EmailAddress, StringLength(256)]
    public string? Email { get; init; }

    [StringLength(32)]
    public string? Phone { get; init; }

    [Url, StringLength(256)]
    public string? Website { get; init; }

    [StringLength(200)]
    public string? AddressLine1 { get; init; }

    [StringLength(100)]
    public string? City { get; init; }

    [StringLength(100)]
    public string? Country { get; init; }

    [StringLength(64)]
    public string? TaxNumber { get; init; }

    [StringLength(200)]
    public string? InsuranceProvider { get; init; }

    [StringLength(100)]
    public string? InsurancePolicyNumber { get; init; }

    public DateOnly? InsuranceExpiresOn { get; init; }

    [StringLength(4000)]
    public string? Notes { get; init; }
}

public sealed record CreateVendorRequest : VendorFieldsRequest
{
    [Required, StringLength(32, MinimumLength = 1)]
    [RegularExpression("^[A-Za-z0-9][A-Za-z0-9_.-]*$", ErrorMessage = "Code may contain only letters, digits, '-', '_' and '.'.")]
    public string Code { get; init; } = string.Empty;
}

public sealed record UpdateVendorRequest : VendorFieldsRequest
{
    [EnumDataType(typeof(VendorStatus))]
    public VendorStatus Status { get; init; }
}

public sealed record VendorContactRequest
{
    [Required, StringLength(200, MinimumLength = 1)]
    public string Name { get; init; } = string.Empty;

    [EmailAddress, StringLength(256)]
    public string? Email { get; init; }

    [StringLength(32)]
    public string? Phone { get; init; }

    [StringLength(150)]
    public string? JobTitle { get; init; }

    public bool IsPrimary { get; init; }

    /// <summary>
    /// The account this person signs in with. Linking it scopes the account to this
    /// vendor's work. An account can be linked to one vendor only.
    /// </summary>
    public Guid? UserId { get; init; }
}

public sealed record ServiceLevelRequest
{
    [EnumDataType(typeof(WorkOrderPriority))]
    public WorkOrderPriority Priority { get; init; }

    [Range(1, 525600)]
    public int ResponseMinutes { get; init; }

    [Range(1, 525600)]
    public int ResolutionMinutes { get; init; }
}

public abstract record ContractFieldsRequest
{
    [Required, StringLength(200, MinimumLength = 1)]
    public string Title { get; init; } = string.Empty;

    [StringLength(4000)]
    public string? Scope { get; init; }

    /// <summary>Null for an estate-wide contract.</summary>
    public Guid? SiteId { get; init; }

    public DateOnly StartsOn { get; init; }

    public DateOnly EndsOn { get; init; }

    [Range(0, 365)]
    public int RenewalNoticeDays { get; init; } = 60;

    [Range(typeof(decimal), "0", "9999999999999999")]
    public decimal? Value { get; init; }

    [RegularExpression("^[A-Za-z]{3}$", ErrorMessage = "Currency code must be a three-letter ISO 4217 code.")]
    public string? CurrencyCode { get; init; }

    /// <summary>One target per priority at most. Replaces the contract's service levels.</summary>
    [MaxLength(4)]
    public IReadOnlyList<ServiceLevelRequest> ServiceLevels { get; init; } = Array.Empty<ServiceLevelRequest>();
}

public sealed record CreateContractRequest : ContractFieldsRequest
{
    [Required, StringLength(64, MinimumLength = 1)]
    public string Reference { get; init; } = string.Empty;
}

public sealed record UpdateContractRequest : ContractFieldsRequest;

public sealed record TerminateContractRequest
{
    [Required, StringLength(400, MinimumLength = 1)]
    public string Reason { get; init; } = string.Empty;
}

public sealed record CreateVendorEvaluationRequest
{
    public DateOnly PeriodStart { get; init; }

    public DateOnly PeriodEnd { get; init; }

    [Range(1, 5)]
    public int QualityScore { get; init; }

    [Range(1, 5)]
    public int TimelinessScore { get; init; }

    [Range(1, 5)]
    public int CostScore { get; init; }

    [Range(1, 5)]
    public int SafetyScore { get; init; }

    [StringLength(4000)]
    public string? Comments { get; init; }
}

/// <summary>What Maintenance says about a vendor over a period. Computed, not typed in.</summary>
public sealed record VendorPerformanceResponse
{
    public DateOnly From { get; init; }

    public DateOnly To { get; init; }

    public int WorkOrdersAssigned { get; init; }

    public int WorkOrdersCompleted { get; init; }

    /// <summary>Completed by their due date, or completed with no due date set.</summary>
    public int WorkOrdersOnTime { get; init; }

    public decimal? OnTimePercent { get; init; }

    /// <summary>Assignment to work starting, on average.</summary>
    public int? AverageResponseMinutes { get; init; }

    /// <summary>Assignment to completion, on average.</summary>
    public int? AverageResolutionMinutes { get; init; }

    public int OpenWorkOrders { get; init; }
}

public sealed record AssignableVendorResponse
{
    public Guid Id { get; init; }

    public string Code { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string? Trade { get; init; }
}

public sealed record VendorSearchQuery
{
    /// <summary>Matches code, name and trade.</summary>
    [StringLength(200)]
    public string? Search { get; init; }

    [EnumDataType(typeof(VendorStatus))]
    public VendorStatus? Status { get; init; }

    [StringLength(100)]
    public string? Trade { get; init; }

    /// <summary>Only vendors whose insurance lapses within this many days, or has lapsed.</summary>
    [Range(0, 3650)]
    public int? InsuranceExpiringWithinDays { get; init; }

    [Range(1, int.MaxValue)]
    public int Page { get; init; } = 1;

    [Range(1, 200)]
    public int PageSize { get; init; } = 25;

    [OneOf("name", "code", "insuranceExpiresOn")]
    public string? SortBy { get; init; }

    public bool SortDescending { get; init; }
}
