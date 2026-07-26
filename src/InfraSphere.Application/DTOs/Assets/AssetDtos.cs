using System.ComponentModel.DataAnnotations;
using InfraSphere.Application.Common;
using InfraSphere.Domain.Enums;

namespace InfraSphere.Application.DTOs.Assets;

// -----------------------------------------------------------------------------
// Categories
// -----------------------------------------------------------------------------

public sealed record AssetCategoryResponse
{
    public Guid Id { get; init; }

    public Guid? ParentCategoryId { get; init; }

    public string Code { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string? Description { get; init; }

    /// <summary>"HVAC/CHILLER/CENTRIFUGAL". Sorting by it lists the tree depth-first.</summary>
    public string Path { get; init; } = string.Empty;

    public int Depth { get; init; }

    public AssetCriticality? DefaultCriticality { get; init; }

    public int? ExpectedLifeMonths { get; init; }

    public bool IsActive { get; init; }
}

public sealed record CreateAssetCategoryRequest
{
    /// <summary>Null for a root category. Fixed once created.</summary>
    public Guid? ParentCategoryId { get; init; }

    /// <summary>Unique across the estate. Stored upper-case. Fixed once created: it is part of every descendant's path.</summary>
    [Required, StringLength(32, MinimumLength = 1)]
    [RegularExpression("^[A-Za-z0-9][A-Za-z0-9_.-]*$", ErrorMessage = "Code may contain only letters, digits, '-', '_' and '.'.")]
    public string Code { get; init; } = string.Empty;

    [Required, StringLength(150, MinimumLength = 1)]
    public string Name { get; init; } = string.Empty;

    [StringLength(400)]
    public string? Description { get; init; }

    [EnumDataType(typeof(AssetCriticality))]
    public AssetCriticality? DefaultCriticality { get; init; }

    [Range(1, 1200)]
    public int? ExpectedLifeMonths { get; init; }
}

public sealed record UpdateAssetCategoryRequest
{
    [Required, StringLength(150, MinimumLength = 1)]
    public string Name { get; init; } = string.Empty;

    [StringLength(400)]
    public string? Description { get; init; }

    [EnumDataType(typeof(AssetCriticality))]
    public AssetCriticality? DefaultCriticality { get; init; }

    [Range(1, 1200)]
    public int? ExpectedLifeMonths { get; init; }

    /// <summary>Inactive categories stay on existing assets but are not offered for new ones.</summary>
    public bool IsActive { get; init; } = true;
}

// -----------------------------------------------------------------------------
// Locations
// -----------------------------------------------------------------------------

public sealed record LocationResponse
{
    public Guid Id { get; init; }

    public Guid SiteId { get; init; }

    public Guid? ParentLocationId { get; init; }

    public LocationType Type { get; init; }

    public string Code { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string Path { get; init; } = string.Empty;

    public int Depth { get; init; }

    public decimal? GrossAreaSqFt { get; init; }

    public bool IsActive { get; init; }
}

public sealed record CreateLocationRequest
{
    /// <summary>Null for a location directly beneath the site. Must be in the same site.</summary>
    public Guid? ParentLocationId { get; init; }

    [EnumDataType(typeof(LocationType))]
    public LocationType Type { get; init; }

    /// <summary>Unique within the site. Stored upper-case. Fixed once created.</summary>
    [Required, StringLength(64, MinimumLength = 1)]
    [RegularExpression("^[A-Za-z0-9][A-Za-z0-9_.-]*$", ErrorMessage = "Code may contain only letters, digits, '-', '_' and '.'.")]
    public string Code { get; init; } = string.Empty;

    [Required, StringLength(200, MinimumLength = 1)]
    public string Name { get; init; } = string.Empty;

    [Range(typeof(decimal), "0", "999999999999")]
    public decimal? GrossAreaSqFt { get; init; }
}

public sealed record UpdateLocationRequest
{
    [EnumDataType(typeof(LocationType))]
    public LocationType Type { get; init; }

    [Required, StringLength(200, MinimumLength = 1)]
    public string Name { get; init; } = string.Empty;

    [Range(typeof(decimal), "0", "999999999999")]
    public decimal? GrossAreaSqFt { get; init; }

    public bool IsActive { get; init; } = true;
}

// -----------------------------------------------------------------------------
// Assets
// -----------------------------------------------------------------------------

/// <summary>Row shape for the asset register. Narrow, so the grid query stays cheap.</summary>
public sealed record AssetSummaryResponse
{
    public Guid Id { get; init; }

    public string AssetTag { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public AssetStatus Status { get; init; }

    public AssetCriticality Criticality { get; init; }

    public Guid CategoryId { get; init; }

    public string CategoryName { get; init; } = string.Empty;

    public Guid SiteId { get; init; }

    public string SiteCode { get; init; } = string.Empty;

    public string SiteName { get; init; } = string.Empty;

    public Guid? LocationId { get; init; }

    public string? LocationName { get; init; }

    public string? LocationPath { get; init; }

    public string? Manufacturer { get; init; }

    public string? Model { get; init; }

    public string? SerialNumber { get; init; }

    public DateTime CreatedAtUtc { get; init; }

    public DateTime? UpdatedAtUtc { get; init; }
}

public sealed record AssetReference
{
    public Guid Id { get; init; }

    public string AssetTag { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public AssetStatus Status { get; init; }
}

public sealed record AssetDetailResponse
{
    public Guid Id { get; init; }

    public string AssetTag { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string? Description { get; init; }

    public AssetStatus Status { get; init; }

    public AssetCriticality Criticality { get; init; }

    public Guid CategoryId { get; init; }

    public string CategoryName { get; init; } = string.Empty;

    public string CategoryPath { get; init; } = string.Empty;

    public Guid SiteId { get; init; }

    public string SiteCode { get; init; } = string.Empty;

    public string SiteName { get; init; } = string.Empty;

    public Guid? LocationId { get; init; }

    public string? LocationName { get; init; }

    public string? LocationPath { get; init; }

    public AssetReference? ParentAsset { get; init; }

    public IReadOnlyList<AssetReference> Components { get; init; } = Array.Empty<AssetReference>();

    public string? Manufacturer { get; init; }

    public string? Model { get; init; }

    public string? SerialNumber { get; init; }

    public string? Barcode { get; init; }

    public DateOnly? PurchaseDate { get; init; }

    public decimal? PurchaseCost { get; init; }

    public string? CurrencyCode { get; init; }

    public DateOnly? CommissionedOn { get; init; }

    public DateOnly? WarrantyExpiresOn { get; init; }

    public int? ExpectedLifeMonths { get; init; }

    public DateTime? RetiredAtUtc { get; init; }

    public string? RetirementReason { get; init; }

    public DateTime? DisposedAtUtc { get; init; }

    public string? Notes { get; init; }

    public DateTime CreatedAtUtc { get; init; }

    public DateTime? UpdatedAtUtc { get; init; }

    /// <summary>
    /// Send this back on <c>PUT /assets/{id}</c>. If someone else saved in between, the
    /// update is refused with <c>conflict.concurrent_update</c> instead of overwriting them.
    /// </summary>
    public uint Version { get; init; }
}

/// <summary>The descriptive fields an asset has, shared by registration and edit.</summary>
public abstract record AssetFieldsRequest
{
    /// <summary>The printed label. Unique across the estate. Stored upper-case.</summary>
    [Required, StringLength(64, MinimumLength = 1)]
    [RegularExpression("^[A-Za-z0-9][A-Za-z0-9_./-]*$", ErrorMessage = "Asset tag may contain only letters, digits, '-', '_', '.' and '/'.")]
    public string AssetTag { get; init; } = string.Empty;

    [Required, StringLength(200, MinimumLength = 1)]
    public string Name { get; init; } = string.Empty;

    [StringLength(2000)]
    public string? Description { get; init; }

    public Guid CategoryId { get; init; }

    /// <summary>A component of another asset at the same site. Null for a free-standing asset.</summary>
    public Guid? ParentAssetId { get; init; }

    /// <summary>Defaults to the category's default criticality, then to Medium.</summary>
    [EnumDataType(typeof(AssetCriticality))]
    public AssetCriticality? Criticality { get; init; }

    [StringLength(150)]
    public string? Manufacturer { get; init; }

    [StringLength(150)]
    public string? Model { get; init; }

    [StringLength(150)]
    public string? SerialNumber { get; init; }

    [StringLength(128)]
    public string? Barcode { get; init; }

    public DateOnly? PurchaseDate { get; init; }

    [Range(typeof(decimal), "0", "9999999999999999")]
    public decimal? PurchaseCost { get; init; }

    /// <summary>ISO 4217, e.g. "USD". Required whenever a purchase cost is given.</summary>
    [RegularExpression("^[A-Za-z]{3}$", ErrorMessage = "Currency code must be a three-letter ISO 4217 code.")]
    public string? CurrencyCode { get; init; }

    public DateOnly? WarrantyExpiresOn { get; init; }

    [Range(1, 1200)]
    public int? ExpectedLifeMonths { get; init; }

    [StringLength(4000)]
    public string? Notes { get; init; }
}

public sealed record CreateAssetRequest : AssetFieldsRequest
{
    public Guid SiteId { get; init; }

    /// <summary>Must be a location in <see cref="SiteId"/>. Null when not yet placed.</summary>
    public Guid? LocationId { get; init; }

    /// <summary>
    /// Planned (the default) or InService, for registering equipment already running.
    /// Any other status is reached through the status endpoint afterwards.
    /// </summary>
    [EnumDataType(typeof(AssetStatus))]
    public AssetStatus? InitialStatus { get; init; }

    public DateOnly? CommissionedOn { get; init; }
}

/// <summary>
/// Edits the master record. Site and location are not here — moving an asset is
/// <c>POST /assets/{id}/move</c>, under <c>assets.transfer</c> — and neither is status.
/// </summary>
public sealed record UpdateAssetRequest : AssetFieldsRequest
{
    public DateOnly? CommissionedOn { get; init; }

    /// <summary>The <c>version</c> from the copy being edited.</summary>
    [Required]
    public uint? Version { get; init; }
}

public sealed record ChangeAssetStatusRequest
{
    /// <summary>InService, UnderMaintenance or OutOfService.</summary>
    [EnumDataType(typeof(AssetStatus))]
    public AssetStatus Status { get; init; }

    [StringLength(2000)]
    public string? Notes { get; init; }
}

/// <summary>
/// Moves an asset. Within its site this is a relocation; to another site it is a
/// transfer, which changes who can see the asset. The caller must have both sites in scope.
/// </summary>
public sealed record MoveAssetRequest
{
    public Guid SiteId { get; init; }

    /// <summary>A location in <see cref="SiteId"/>, or null to leave the asset unplaced.</summary>
    public Guid? LocationId { get; init; }

    [StringLength(2000)]
    public string? Notes { get; init; }
}

public sealed record RetireAssetRequest
{
    [StringLength(400)]
    public string? Reason { get; init; }
}

public sealed record AssetLifecycleEventResponse
{
    public long Id { get; init; }

    public AssetLifecycleEventType EventType { get; init; }

    public DateTime OccurredAtUtc { get; init; }

    public string? ActorEmail { get; init; }

    public string? FromSiteName { get; init; }

    public string? ToSiteName { get; init; }

    public string? FromLocationPath { get; init; }

    public string? ToLocationPath { get; init; }

    public AssetStatus? FromStatus { get; init; }

    public AssetStatus? ToStatus { get; init; }

    public string? Notes { get; init; }

    /// <summary>JSON, as stored. For an update, the names of the fields that changed.</summary>
    public string? Details { get; init; }
}

/// <summary>Filter, sort and page parameters for the asset register.</summary>
public sealed record AssetSearchQuery
{
    /// <summary>Matches tag, name, serial number, barcode, manufacturer and model.</summary>
    [StringLength(200)]
    public string? Search { get; init; }

    public Guid? SiteId { get; init; }

    /// <summary>Includes every category beneath this one.</summary>
    public Guid? CategoryId { get; init; }

    /// <summary>Includes every location beneath this one.</summary>
    public Guid? LocationId { get; init; }

    [EnumDataType(typeof(AssetStatus))]
    public AssetStatus? Status { get; init; }

    [EnumDataType(typeof(AssetCriticality))]
    public AssetCriticality? Criticality { get; init; }

    /// <summary>Retired and disposed assets are left out unless asked for, or unless <see cref="Status"/> names one.</summary>
    public bool IncludeRetired { get; init; }

    [Range(1, int.MaxValue)]
    public int Page { get; init; } = 1;

    [Range(1, 200)]
    public int PageSize { get; init; } = 25;

    /// <summary>One of: assetTag, name, status, criticality, createdAt, updatedAt. Defaults to assetTag.</summary>
    [OneOf("assetTag", "name", "status", "criticality", "createdAt", "updatedAt")]
    public string? SortBy { get; init; }

    public bool SortDescending { get; init; }
}

/// <summary>
/// What the asset service resolved a search to, so the repository applies one filter for
/// each concern rather than re-deriving them.
/// </summary>
public sealed record AssetSearchCriteria
{
    public required AssetSearchQuery Query { get; init; }

    public required SiteScope Scope { get; init; }

    /// <summary>Path of the category filter, for the prefix match. Null when not filtering by category.</summary>
    public string? CategoryPath { get; init; }

    /// <summary>Site and path of the location filter. Null when not filtering by location.</summary>
    public (Guid SiteId, string Path)? Location { get; init; }
}
