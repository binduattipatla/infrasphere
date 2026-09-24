using System.ComponentModel.DataAnnotations;
using InfraSphere.Application.Common;
using InfraSphere.Domain.Enums;

namespace InfraSphere.Application.DTOs.Compliance;

public sealed record ObligationSummaryResponse
{
    public Guid Id { get; init; }

    public string Code { get; init; } = string.Empty;

    public string Title { get; init; } = string.Empty;

    public string Regime { get; init; } = string.Empty;

    public Guid SiteId { get; init; }

    public string SiteCode { get; init; } = string.Empty;

    public Guid? AssetId { get; init; }

    public string? AssetTag { get; init; }

    public string? OwnerName { get; init; }

    public RecurrenceUnit IntervalUnit { get; init; }

    public int IntervalValue { get; init; }

    public DateOnly NextDueOn { get; init; }

    public AttestationOutcome? LastOutcome { get; init; }

    public DateOnly? LastPerformedOn { get; init; }

    public ComplianceStatus Status { get; init; }
}

public sealed record AttestationResponse
{
    public Guid Id { get; init; }

    public DateOnly PerformedOn { get; init; }

    public AttestationOutcome Outcome { get; init; }

    public string? PerformedBy { get; init; }

    public string? EvidenceReference { get; init; }

    public string? Notes { get; init; }

    public Guid? WorkOrderId { get; init; }

    public string? WorkOrderReference { get; init; }

    public string? ActorEmail { get; init; }

    public DateTime AttestedAtUtc { get; init; }
}

public sealed record ObligationDetailResponse
{
    public Guid Id { get; init; }

    public string Code { get; init; } = string.Empty;

    public string Title { get; init; } = string.Empty;

    public string? Description { get; init; }

    public string Regime { get; init; } = string.Empty;

    public string? Reference { get; init; }

    public Guid SiteId { get; init; }

    public string SiteCode { get; init; } = string.Empty;

    public string SiteName { get; init; } = string.Empty;

    public Guid? AssetId { get; init; }

    public string? AssetTag { get; init; }

    public string? AssetName { get; init; }

    public Guid? OwnerUserId { get; init; }

    public string? OwnerName { get; init; }

    public RecurrenceUnit IntervalUnit { get; init; }

    public int IntervalValue { get; init; }

    public DateOnly NextDueOn { get; init; }

    public AttestationOutcome? LastOutcome { get; init; }

    public DateOnly? LastPerformedOn { get; init; }

    public ComplianceStatus Status { get; init; }

    public bool IsActive { get; init; }

    public IReadOnlyList<AttestationResponse> Attestations { get; init; } = Array.Empty<AttestationResponse>();
}

public abstract record ObligationFieldsRequest
{
    [Required, StringLength(200, MinimumLength = 1)]
    public string Title { get; init; } = string.Empty;

    [StringLength(4000)]
    public string? Description { get; init; }

    [Required, StringLength(100, MinimumLength = 1)]
    public string Regime { get; init; } = string.Empty;

    [StringLength(200)]
    public string? Reference { get; init; }

    public Guid? AssetId { get; init; }

    public Guid? OwnerUserId { get; init; }

    [EnumDataType(typeof(RecurrenceUnit))]
    public RecurrenceUnit IntervalUnit { get; init; } = RecurrenceUnit.Year;

    [Range(1, 366)]
    public int IntervalValue { get; init; } = 1;

    public DateOnly NextDueOn { get; init; }
}

public sealed record CreateObligationRequest : ObligationFieldsRequest
{
    [Required, StringLength(64, MinimumLength = 1)]
    [RegularExpression("^[A-Za-z0-9][A-Za-z0-9_.-]*$", ErrorMessage = "Code may contain only letters, digits, '-', '_' and '.'.")]
    public string Code { get; init; } = string.Empty;

    public Guid SiteId { get; init; }
}

public sealed record UpdateObligationRequest : ObligationFieldsRequest
{
    public bool IsActive { get; init; } = true;
}

public sealed record RecordAttestationRequest
{
    public DateOnly PerformedOn { get; init; }

    [EnumDataType(typeof(AttestationOutcome))]
    public AttestationOutcome Outcome { get; init; }

    [StringLength(200)]
    public string? PerformedBy { get; init; }

    /// <summary>The certificate or report number. Required: compliance is evidence.</summary>
    [Required, StringLength(200, MinimumLength = 1)]
    public string EvidenceReference { get; init; } = string.Empty;

    [StringLength(4000)]
    public string? Notes { get; init; }

    /// <summary>On a fail, raise a corrective work order. Needs <c>maintenance.create</c>.</summary>
    public bool RaiseWorkOrder { get; init; }
}

public sealed record ObligationSearchQuery
{
    [StringLength(200)]
    public string? Search { get; init; }

    public Guid? SiteId { get; init; }

    public Guid? AssetId { get; init; }

    [StringLength(100)]
    public string? Regime { get; init; }

    [EnumDataType(typeof(ComplianceStatus))]
    public ComplianceStatus? Status { get; init; }

    /// <summary>Inactive obligations are left out unless asked for, or unless <see cref="Status"/> is Inactive.</summary>
    public bool IncludeInactive { get; init; }

    [Range(1, int.MaxValue)]
    public int Page { get; init; } = 1;

    [Range(1, 200)]
    public int PageSize { get; init; } = 25;
}

public sealed record ComplianceCounts
{
    public int Total { get; init; }

    public int Compliant { get; init; }

    public int DueSoon { get; init; }

    public int Overdue { get; init; }

    public int NonCompliant { get; init; }

    /// <summary>Compliant or due soon, as a share of the total. Null with nothing to measure.</summary>
    public decimal? CompliancePercent => Total == 0 ? null : Math.Round(100m * (Compliant + DueSoon) / Total, 1);
}

public sealed record SiteComplianceResponse
{
    public Guid SiteId { get; init; }

    public string SiteCode { get; init; } = string.Empty;

    public string SiteName { get; init; } = string.Empty;

    public ComplianceCounts Counts { get; init; } = new();
}

public sealed record ComplianceSummaryResponse
{
    public ComplianceCounts Overall { get; init; } = new();

    public IReadOnlyList<SiteComplianceResponse> Sites { get; init; } = Array.Empty<SiteComplianceResponse>();

    public IReadOnlyDictionary<string, ComplianceCounts> Regimes { get; init; } = new Dictionary<string, ComplianceCounts>();
}

// -----------------------------------------------------------------------------
// The audit trail
// -----------------------------------------------------------------------------

public sealed record AuditLogResponse
{
    public long Id { get; init; }

    public DateTime OccurredAtUtc { get; init; }

    public string? ActorEmail { get; init; }

    public string EventType { get; init; } = string.Empty;

    public string? EntityType { get; init; }

    public string? EntityId { get; init; }

    public bool Succeeded { get; init; }

    public string? IpAddress { get; init; }

    public string? Details { get; init; }
}

public sealed record AuditSearchQuery
{
    /// <summary>A prefix: "auth.login" matches both succeeded and failed sign-ins.</summary>
    [StringLength(100)]
    public string? EventType { get; init; }

    [StringLength(256)]
    public string? ActorEmail { get; init; }

    [StringLength(100)]
    public string? EntityType { get; init; }

    [StringLength(100)]
    public string? EntityId { get; init; }

    public bool? Succeeded { get; init; }

    public DateTime? FromUtc { get; init; }

    public DateTime? ToUtc { get; init; }

    [Range(1, int.MaxValue)]
    public int Page { get; init; } = 1;

    [Range(1, 200)]
    public int PageSize { get; init; } = 50;
}
