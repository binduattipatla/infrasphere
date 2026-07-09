using InfraSphere.Domain.Common;
using InfraSphere.Domain.Enums;

namespace InfraSphere.Domain.Entities;

/// <summary>
/// One append-only entry in an asset's history: registered, commissioned, moved, retired.
/// </summary>
/// <remarks>
/// Nothing updates or deletes a row once written. The current state lives on
/// <see cref="Asset"/>; this table is how it got there. The before-and-after columns are
/// populated only for the event types they apply to. <see cref="ActorEmail"/> is
/// denormalised for the same reason as on <see cref="AuditLog"/>: the history must stay
/// readable after the account that made it is gone.
/// </remarks>
public class AssetLifecycleEvent
{
    public long Id { get; set; }

    public Guid AssetId { get; set; }

    public Asset Asset { get; set; } = null!;

    public AssetLifecycleEventType EventType { get; set; }

    public DateTime OccurredAtUtc { get; set; }

    public Guid? PerformedByUserId { get; set; }

    public User? PerformedByUser { get; set; }

    public string? ActorEmail { get; set; }

    public Guid? FromSiteId { get; set; }

    public Guid? ToSiteId { get; set; }

    public Guid? FromLocationId { get; set; }

    public Guid? ToLocationId { get; set; }

    public AssetStatus? FromStatus { get; set; }

    public AssetStatus? ToStatus { get; set; }

    public string? Notes { get; set; }

    /// <summary>Free-form JSON for anything the fixed columns do not cover.</summary>
    public string? Details { get; set; }
}

/// <summary>
/// A file attached to an asset: a manual, a warranty, a test certificate.
/// </summary>
/// <remarks>
/// The row is metadata only. The bytes live in object storage under
/// <see cref="StorageKey"/>; a database is the wrong place for a 40MB PDF.
/// </remarks>
public class AssetDocument
{
    public Guid Id { get; set; }

    public Guid AssetId { get; set; }

    public Asset Asset { get; set; } = null!;

    public AssetDocumentType DocumentType { get; set; }

    public string Title { get; set; } = string.Empty;

    public string FileName { get; set; } = string.Empty;

    public string ContentType { get; set; } = string.Empty;

    public long SizeBytes { get; set; }

    /// <summary>Opaque key in the document store. Never a path a client can request directly.</summary>
    public string StorageKey { get; set; } = string.Empty;

    /// <summary>Expiry of a certificate or warranty. Compliance reports on what is about to lapse.</summary>
    public DateOnly? ValidUntil { get; set; }

    public Guid? UploadedByUserId { get; set; }

    public User? UploadedByUser { get; set; }

    public DateTime UploadedAtUtc { get; set; }
}

/// <summary>
/// Something measurable on an asset: run hours, energy drawn, discharge pressure.
/// </summary>
/// <remarks>
/// Separate from the readings so that the unit and type are stated once. A reading of
/// "4,120" means nothing without knowing it is hours and that it only goes up.
/// </remarks>
public class AssetMeter : AuditableEntity
{
    public Guid Id { get; set; }

    public Guid AssetId { get; set; }

    public Asset Asset { get; set; } = null!;

    /// <summary>Short identifier, unique within the asset (e.g. "RUN-HRS").</summary>
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>Unit of measure as displayed: "h", "kWh", "°C", "bar".</summary>
    public string Unit { get; set; } = string.Empty;

    public MeterType MeterType { get; set; }

    public bool IsActive { get; set; } = true;

    public ICollection<MeterReading> Readings { get; set; } = new List<MeterReading>();
}

/// <summary>
/// One value taken from a meter at a moment in time. Drives usage-based maintenance.
/// </summary>
public class MeterReading
{
    public long Id { get; set; }

    public Guid MeterId { get; set; }

    public AssetMeter Meter { get; set; } = null!;

    public decimal Value { get; set; }

    /// <summary>When the value was true, which for a manual reading is earlier than when it was typed in.</summary>
    public DateTime ReadAtUtc { get; set; }

    public MeterReadingSource Source { get; set; }

    public Guid? RecordedByUserId { get; set; }

    public User? RecordedByUser { get; set; }

    public string? Notes { get; set; }

    public DateTime CreatedAtUtc { get; set; }
}
