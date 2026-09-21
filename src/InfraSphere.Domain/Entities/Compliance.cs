using InfraSphere.Domain.Common;
using InfraSphere.Domain.Enums;

namespace InfraSphere.Domain.Entities;

/// <summary>
/// A statutory or contractual duty that recurs: "annual fire alarm inspection at Phoenix",
/// "six-monthly lift thorough examination of PHX-LF-0001", "legionella risk assessment".
/// </summary>
/// <remarks>
/// Compliance is evidence, not intention. An obligation is satisfied only by an
/// <see cref="ComplianceAttestation"/> — who checked, when, what they found, and the
/// certificate or report that proves it — and its status is worked out from that record,
/// never typed in. Attestations are append-only: a failed inspection stays on the record
/// after the re-test passes.
/// </remarks>
public class ComplianceObligation : AuditableEntity
{
    /// <summary>"Due soon" begins this many days before the due date.</summary>
    public const int DueSoonDays = 30;

    public Guid Id { get; set; }

    /// <summary>Short, unique across the estate, e.g. "PHX-FIRE-ALARM".</summary>
    public string Code { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string? Description { get; set; }

    /// <summary>The regime it falls under: "Fire safety", "LOLER", "Legionella", "Electrical".</summary>
    public string Regime { get; set; } = string.Empty;

    /// <summary>The regulation, standard or clause, e.g. "BS 5839-1 §45".</summary>
    public string? Reference { get; set; }

    public Guid SiteId { get; set; }

    public Site Site { get; set; } = null!;

    /// <summary>The asset the duty is about, when it is about one.</summary>
    public Guid? AssetId { get; set; }

    public Asset? Asset { get; set; }

    /// <summary>The person accountable for keeping it in date.</summary>
    public Guid? OwnerUserId { get; set; }

    public User? OwnerUser { get; set; }

    public RecurrenceUnit IntervalUnit { get; set; } = RecurrenceUnit.Year;

    public int IntervalValue { get; set; } = 1;

    public DateOnly NextDueOn { get; set; }

    /// <summary>Outcome of the most recent attestation; null when none has been recorded.</summary>
    public AttestationOutcome? LastOutcome { get; set; }

    public DateOnly? LastPerformedOn { get; set; }

    public bool IsActive { get; set; } = true;

    public ICollection<ComplianceAttestation> Attestations { get; set; } = new List<ComplianceAttestation>();

    public DateOnly Advance(DateOnly from) => IntervalUnit switch
    {
        RecurrenceUnit.Day => from.AddDays(IntervalValue),
        RecurrenceUnit.Week => from.AddDays(7 * IntervalValue),
        RecurrenceUnit.Month => from.AddMonths(IntervalValue),
        RecurrenceUnit.Year => from.AddYears(IntervalValue),
        _ => throw new ArgumentOutOfRangeException(nameof(IntervalUnit), IntervalUnit, null)
    };

    /// <summary>
    /// Where the obligation stands today. A failed last check is non-compliant whatever the
    /// date says: the duty was examined and found wanting, and the re-test has not passed yet.
    /// </summary>
    public ComplianceStatus StatusOn(DateOnly today) =>
        !IsActive ? ComplianceStatus.Inactive
        : LastOutcome == AttestationOutcome.Fail ? ComplianceStatus.NonCompliant
        : NextDueOn < today ? ComplianceStatus.Overdue
        : NextDueOn <= today.AddDays(DueSoonDays) ? ComplianceStatus.DueSoon
        : ComplianceStatus.Compliant;

    /// <summary>
    /// Records the outcome of a check. A pass moves the next due date one interval on from
    /// the date the check was done — not from the old due date, so a late check does not
    /// leave the next one already overdue. A fail leaves the due date where it is.
    /// </summary>
    public void RecordOutcome(AttestationOutcome outcome, DateOnly performedOn)
    {
        // An attestation for an earlier date than the last one is history being filled in;
        // it must not roll the schedule backwards.
        if (LastPerformedOn is { } last && performedOn < last)
        {
            return;
        }

        LastOutcome = outcome;
        LastPerformedOn = performedOn;

        if (outcome != AttestationOutcome.Fail)
        {
            NextDueOn = Advance(performedOn);
        }
    }
}

/// <summary>
/// The evidence that an obligation was met — or that it was not. Append-only.
/// </summary>
public class ComplianceAttestation
{
    public Guid Id { get; set; }

    public Guid ObligationId { get; set; }

    public ComplianceObligation Obligation { get; set; } = null!;

    public DateOnly PerformedOn { get; set; }

    public AttestationOutcome Outcome { get; set; }

    /// <summary>Who did the inspection: an engineer, a contractor, an insurer's surveyor.</summary>
    public string? PerformedBy { get; set; }

    /// <summary>The certificate or report number that proves it.</summary>
    public string? EvidenceReference { get; set; }

    public string? Notes { get; set; }

    /// <summary>A corrective work order raised from a failure.</summary>
    public Guid? WorkOrderId { get; set; }

    public Guid? AttestedByUserId { get; set; }

    public User? AttestedByUser { get; set; }

    public string? ActorEmail { get; set; }

    public DateTime AttestedAtUtc { get; set; }
}
