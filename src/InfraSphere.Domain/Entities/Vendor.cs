using InfraSphere.Domain.Common;
using InfraSphere.Domain.Enums;

namespace InfraSphere.Domain.Entities;

/// <summary>
/// A contractor: the company that does the work the in-house team does not.
/// </summary>
/// <remarks>
/// Vendors are estate-wide, not site-owned — one HVAC contractor serves every campus. What
/// restricts a vendor is its contracts (which may name a site) and the rule in
/// <see cref="CanTakeWork"/>, which the assignment path checks every time: an inactive
/// vendor, or one whose insurance has lapsed, is not given work.
/// </remarks>
public class Vendor : AuditableEntity
{
    public Guid Id { get; set; }

    /// <summary>Short code, unique across the estate (e.g. "ARCTIC").</summary>
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>The trade, e.g. "HVAC", "Electrical", "Lifts". Free text: estates name trades differently.</summary>
    public string? Trade { get; set; }

    public VendorStatus Status { get; set; } = VendorStatus.Prospective;

    public string? Email { get; set; }

    public string? Phone { get; set; }

    public string? Website { get; set; }

    public string? AddressLine1 { get; set; }

    public string? City { get; set; }

    public string? Country { get; set; }

    public string? TaxNumber { get; set; }

    public string? InsuranceProvider { get; set; }

    public string? InsurancePolicyNumber { get; set; }

    /// <summary>When public liability cover lapses. No date on record means no cover on record.</summary>
    public DateOnly? InsuranceExpiresOn { get; set; }

    public string? Notes { get; set; }

    public ICollection<VendorContact> Contacts { get; set; } = new List<VendorContact>();

    public ICollection<Contract> Contracts { get; set; } = new List<Contract>();

    public ICollection<VendorEvaluation> Evaluations { get; set; } = new List<VendorEvaluation>();

    public bool IsInsured(DateOnly today) => InsuranceExpiresOn is { } expires && expires >= today;

    /// <summary>
    /// Whether work may be assigned to this vendor today, and if not, why. The reason is
    /// for a person; null means yes.
    /// </summary>
    public string? CanTakeWork(DateOnly today) =>
        Status != VendorStatus.Active ? $"{Name} is {Status.ToString().ToLowerInvariant()}, not active."
        : InsuranceExpiresOn is null ? $"{Name} has no insurance on record."
        : !IsInsured(today) ? $"{Name}'s insurance lapsed on {InsuranceExpiresOn:yyyy-MM-dd}."
        : null;
}

/// <summary>
/// A person at a vendor. Some hold a <c>Vendor User</c> account, linked through
/// <see cref="UserId"/>; that link is what scopes them to their own company's work.
/// </summary>
public class VendorContact : AuditableEntity
{
    public Guid Id { get; set; }

    public Guid VendorId { get; set; }

    public Vendor Vendor { get; set; } = null!;

    public string Name { get; set; } = string.Empty;

    public string? Email { get; set; }

    public string? Phone { get; set; }

    public string? JobTitle { get; set; }

    public bool IsPrimary { get; set; }

    /// <summary>
    /// The account this person signs in with. Unique: one account works for one vendor,
    /// or the vendor scope would be ambiguous.
    /// </summary>
    public Guid? UserId { get; set; }

    public User? User { get; set; }
}

/// <summary>What a vendor is engaged to do, for how long, and for how much.</summary>
public class Contract : AuditableEntity
{
    public Guid Id { get; set; }

    public Guid VendorId { get; set; }

    public Vendor Vendor { get; set; } = null!;

    /// <summary>Unique across the estate, e.g. the purchase order or contract number.</summary>
    public string Reference { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string? Scope { get; set; }

    /// <summary>The site the contract covers. Null for an estate-wide contract.</summary>
    public Guid? SiteId { get; set; }

    public Site? Site { get; set; }

    public DateOnly StartsOn { get; set; }

    public DateOnly EndsOn { get; set; }

    /// <summary>How long before <see cref="EndsOn"/> a renewal decision is due.</summary>
    public int RenewalNoticeDays { get; set; } = 60;

    public decimal? Value { get; set; }

    public string? CurrencyCode { get; set; }

    public DateTime? TerminatedAtUtc { get; set; }

    public string? TerminationReason { get; set; }

    public ICollection<ServiceLevelAgreement> ServiceLevels { get; set; } = new List<ServiceLevelAgreement>();

    public ContractStatus StatusOn(DateOnly today) =>
        TerminatedAtUtc is not null ? ContractStatus.Terminated
        : today < StartsOn ? ContractStatus.Upcoming
        : today > EndsOn ? ContractStatus.Expired
        : ContractStatus.Active;

    public bool CoversSite(Guid siteId) => SiteId is null || SiteId == siteId;

    public bool RenewalDue(DateOnly today) =>
        StatusOn(today) == ContractStatus.Active && today >= EndsOn.AddDays(-RenewalNoticeDays);
}

/// <summary>Response and resolution targets for one priority under a contract.</summary>
public class ServiceLevelAgreement
{
    public Guid Id { get; set; }

    public Guid ContractId { get; set; }

    public Contract Contract { get; set; } = null!;

    public WorkOrderPriority Priority { get; set; }

    /// <summary>Assignment to work starting.</summary>
    public int ResponseMinutes { get; set; }

    /// <summary>Assignment to work completed.</summary>
    public int ResolutionMinutes { get; set; }
}

/// <summary>
/// A periodic scoring of a vendor. The four scores are judgement, typed in; the work-order
/// figures beside them are computed from Maintenance when the evaluation is recorded, so
/// the judgement sits next to the evidence and neither can be edited afterwards.
/// </summary>
public class VendorEvaluation
{
    public const int MinScore = 1;
    public const int MaxScore = 5;

    public Guid Id { get; set; }

    public Guid VendorId { get; set; }

    public Vendor Vendor { get; set; } = null!;

    public DateOnly PeriodStart { get; set; }

    public DateOnly PeriodEnd { get; set; }

    public int QualityScore { get; set; }

    public int TimelinessScore { get; set; }

    public int CostScore { get; set; }

    public int SafetyScore { get; set; }

    public string? Comments { get; set; }

    public int WorkOrdersCompleted { get; set; }

    public int WorkOrdersOnTime { get; set; }

    public Guid? EvaluatedByUserId { get; set; }

    public User? EvaluatedByUser { get; set; }

    public string? ActorEmail { get; set; }

    public DateTime EvaluatedAtUtc { get; set; }

    public decimal OverallScore => Math.Round((QualityScore + TimelinessScore + CostScore + SafetyScore) / 4m, 2);
}
