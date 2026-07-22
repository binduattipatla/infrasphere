using InfraSphere.Domain.Common;
using InfraSphere.Domain.Enums;

namespace InfraSphere.Domain.Entities;

/// <summary>
/// One thing the organisation maintains: a chiller, a lift, a generator, a fire panel.
/// </summary>
/// <remarks>
/// The master record that work orders, maintenance plans, contracts and tickets all
/// reference. Two rules follow from that:
/// <list type="bullet">
/// <item>An asset is never deleted. Retirement and disposal are statuses, because history,
/// compliance evidence and depreciation go on referring to it afterwards.</item>
/// <item>Its <see cref="SiteId"/> decides who can see it, so moving it between sites is a
/// transfer with its own permission and its own lifecycle event, not an edit.</item>
/// </list>
/// </remarks>
public class Asset : AuditableEntity
{
    public const string AlreadyRetiredCode = "asset.already_retired";
    public const string AlreadyDisposedCode = "asset.already_disposed";
    public const string InvalidStatusTransitionCode = "asset.invalid_status_transition";

    /// <summary>
    /// The statuses an asset moves between while it is in use. Retirement and disposal
    /// have their own methods, and their own permission.
    /// </summary>
    public static IReadOnlySet<AssetStatus> OperationalStatuses { get; } = new HashSet<AssetStatus>
    {
        AssetStatus.InService,
        AssetStatus.UnderMaintenance,
        AssetStatus.OutOfService
    };

    public Guid Id { get; set; }

    /// <summary>The label on the equipment, unique across the estate (e.g. "PHX-CH-0001").</summary>
    public string AssetTag { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    public Guid CategoryId { get; set; }

    public AssetCategory Category { get; set; } = null!;

    public Guid SiteId { get; set; }

    public Site Site { get; set; } = null!;

    /// <summary>Null when the asset is at the site but not yet placed, or is mobile.</summary>
    public Guid? LocationId { get; set; }

    public Location? Location { get; set; }

    /// <summary>The assembly this is a component of: a compressor's chiller, a chiller's plant.</summary>
    public Guid? ParentAssetId { get; set; }

    public Asset? ParentAsset { get; set; }

    public AssetStatus Status { get; set; } = AssetStatus.Planned;

    public AssetCriticality Criticality { get; set; } = AssetCriticality.Medium;

    public string? Manufacturer { get; set; }

    public string? Model { get; set; }

    public string? SerialNumber { get; set; }

    /// <summary>The value encoded on the barcode or QR label, when it differs from the tag.</summary>
    public string? Barcode { get; set; }

    public DateOnly? PurchaseDate { get; set; }

    public decimal? PurchaseCost { get; set; }

    /// <summary>ISO 4217 code for <see cref="PurchaseCost"/>. Required whenever a cost is recorded.</summary>
    public string? CurrencyCode { get; set; }

    public DateOnly? CommissionedOn { get; set; }

    public DateOnly? WarrantyExpiresOn { get; set; }

    /// <summary>Overrides the category's expected life for this particular asset.</summary>
    public int? ExpectedLifeMonths { get; set; }

    public DateTime? RetiredAtUtc { get; set; }

    public string? RetirementReason { get; set; }

    public DateTime? DisposedAtUtc { get; set; }

    public string? Notes { get; set; }

    /// <summary>
    /// Optimistic concurrency token. Two people editing the same asset must not silently
    /// overwrite each other; the second save is refused instead.
    /// </summary>
    public uint Version { get; set; }

    public ICollection<Asset> Components { get; set; } = new List<Asset>();

    public ICollection<AssetLifecycleEvent> LifecycleEvents { get; set; } = new List<AssetLifecycleEvent>();

    public ICollection<AssetDocument> Documents { get; set; } = new List<AssetDocument>();

    public ICollection<AssetMeter> Meters { get; set; } = new List<AssetMeter>();

    /// <summary>True once the asset has left service for good, whether or not it is still on the estate.</summary>
    public bool IsRetired => Status is AssetStatus.Retired or AssetStatus.Disposed;

    /// <summary>Whether new work may be raised against the asset.</summary>
    public bool CanBeMaintained => !IsRetired;

    /// <summary>
    /// Whether <see cref="ChangeStatus"/> would accept <paramref name="target"/>.
    /// </summary>
    /// <remarks>
    /// A planned asset may enter any operational status; an operational one may move to
    /// any other operational status. Nothing goes back to <see cref="AssetStatus.Planned"/>,
    /// and nothing leaves retirement: a retired asset that comes back is a new
    /// registration, because its history up to retirement is evidence and must not be
    /// blurred into a second life.
    /// </remarks>
    public bool CanChangeStatusTo(AssetStatus target) =>
        !IsRetired && target != Status && OperationalStatuses.Contains(target);

    /// <summary>
    /// Moves the asset between operational statuses. Leaving <see cref="AssetStatus.Planned"/>
    /// for the first time commissions it, and records today as the commissioning date
    /// unless one is already set.
    /// </summary>
    /// <returns>True when this change commissioned the asset.</returns>
    /// <exception cref="DomainException">The transition is not allowed.</exception>
    public bool ChangeStatus(AssetStatus target, DateOnly today)
    {
        if (!CanChangeStatusTo(target))
        {
            throw new DomainException(
                InvalidStatusTransitionCode,
                $"An asset that is {Status} cannot be changed to {target}.");
        }

        var commissioning = Status == AssetStatus.Planned;

        Status = target;

        if (commissioning)
        {
            CommissionedOn ??= today;
        }

        return commissioning;
    }

    /// <summary>
    /// Takes the asset out of service for good. It stays on the estate and in every report
    /// that references it.
    /// </summary>
    /// <exception cref="DomainException">The asset is already retired or disposed.</exception>
    public void Retire(DateTime utcNow, string? reason)
    {
        if (IsRetired)
        {
            throw new DomainException(AlreadyRetiredCode, "This asset has already been retired.");
        }

        Status = AssetStatus.Retired;
        RetiredAtUtc = utcNow;
        RetirementReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
    }

    /// <summary>
    /// Records that the asset has physically left the estate. Terminal. An asset still in
    /// service is retired in the same step, so the retirement date is never missing.
    /// </summary>
    /// <exception cref="DomainException">The asset is already disposed.</exception>
    public void MarkDisposed(DateTime utcNow, string? reason = null)
    {
        if (Status == AssetStatus.Disposed)
        {
            throw new DomainException(AlreadyDisposedCode, "This asset has already been disposed of.");
        }

        if (Status != AssetStatus.Retired)
        {
            Retire(utcNow, reason);
        }

        Status = AssetStatus.Disposed;
        DisposedAtUtc = utcNow;
    }
}
