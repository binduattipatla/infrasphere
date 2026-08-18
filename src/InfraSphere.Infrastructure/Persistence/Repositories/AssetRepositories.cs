using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Assets;
using InfraSphere.Domain.Entities;
using InfraSphere.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace InfraSphere.Infrastructure.Persistence.Repositories;

public sealed class AssetCategoryRepository : IAssetCategoryRepository
{
    private readonly InfraSphereDbContext _db;

    public AssetCategoryRepository(InfraSphereDbContext db) => _db = db;

    public Task<AssetCategory?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        _db.AssetCategories.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public async Task<IReadOnlyList<AssetCategory>> ListAsync(bool includeInactive, CancellationToken cancellationToken = default) =>
        await _db.AssetCategories
            .AsNoTracking()
            .Where(c => includeInactive || c.IsActive)
            .OrderBy(c => c.Path)
            .ToListAsync(cancellationToken);

    public Task<bool> CodeExistsAsync(string code, CancellationToken cancellationToken = default) =>
        _db.AssetCategories.AnyAsync(c => c.Code == code, cancellationToken);

    public void Add(AssetCategory category) => _db.AssetCategories.Add(category);
}

public sealed class LocationRepository : ILocationRepository
{
    private readonly InfraSphereDbContext _db;

    public LocationRepository(InfraSphereDbContext db) => _db = db;

    public Task<Location?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        _db.Locations.FirstOrDefaultAsync(l => l.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Location>> ListBySiteAsync(Guid siteId, bool includeInactive, CancellationToken cancellationToken = default) =>
        await _db.Locations
            .AsNoTracking()
            .Where(l => l.SiteId == siteId && (includeInactive || l.IsActive))
            .OrderBy(l => l.Path)
            .ToListAsync(cancellationToken);

    public Task<bool> CodeExistsAsync(Guid siteId, string code, CancellationToken cancellationToken = default) =>
        _db.Locations.AnyAsync(l => l.SiteId == siteId && l.Code == code, cancellationToken);

    public void Add(Location location) => _db.Locations.Add(location);
}

/// <summary>
/// EF Core implementation of <see cref="IAssetRepository"/>.
/// </summary>
/// <remarks>
/// As with users, read paths project straight into DTOs and write paths load tracked
/// entities. Site scope is applied as one predicate on <c>assets.site_id</c>, which the
/// <c>ix_assets_site_id_status</c> index serves.
/// </remarks>
public sealed class AssetRepository : IAssetRepository
{
    private readonly InfraSphereDbContext _db;

    public AssetRepository(InfraSphereDbContext db) => _db = db;

    public Task<Asset?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        _db.Assets.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

    public async Task<AssetDetailResponse?> GetDetailAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var detail = await _db.Assets
            .AsNoTracking()
            .Where(a => a.Id == id)
            .Select(a => new AssetDetailResponse
            {
                Id = a.Id,
                AssetTag = a.AssetTag,
                Name = a.Name,
                Description = a.Description,
                Status = a.Status,
                Criticality = a.Criticality,
                CategoryId = a.CategoryId,
                CategoryName = a.Category.Name,
                CategoryPath = a.Category.Path,
                SiteId = a.SiteId,
                SiteCode = a.Site.Code,
                SiteName = a.Site.Name,
                LocationId = a.LocationId,
                LocationName = a.Location != null ? a.Location.Name : null,
                LocationPath = a.Location != null ? a.Location.Path : null,
                ParentAsset = a.ParentAsset == null
                    ? null
                    : new AssetReference
                    {
                        Id = a.ParentAsset.Id,
                        AssetTag = a.ParentAsset.AssetTag,
                        Name = a.ParentAsset.Name,
                        Status = a.ParentAsset.Status
                    },
                Manufacturer = a.Manufacturer,
                Model = a.Model,
                SerialNumber = a.SerialNumber,
                Barcode = a.Barcode,
                PurchaseDate = a.PurchaseDate,
                PurchaseCost = a.PurchaseCost,
                CurrencyCode = a.CurrencyCode,
                CommissionedOn = a.CommissionedOn,
                WarrantyExpiresOn = a.WarrantyExpiresOn,
                ExpectedLifeMonths = a.ExpectedLifeMonths,
                RetiredAtUtc = a.RetiredAtUtc,
                RetirementReason = a.RetirementReason,
                DisposedAtUtc = a.DisposedAtUtc,
                Notes = a.Notes,
                CreatedAtUtc = a.CreatedAtUtc,
                UpdatedAtUtc = a.UpdatedAtUtc,
                Version = a.Version
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (detail is null)
        {
            return null;
        }

        var components = await _db.Assets
            .AsNoTracking()
            .Where(a => a.ParentAssetId == id)
            .OrderBy(a => a.AssetTag)
            .Select(a => new AssetReference { Id = a.Id, AssetTag = a.AssetTag, Name = a.Name, Status = a.Status })
            .ToListAsync(cancellationToken);

        return detail with { Components = components };
    }

    public async Task<PagedResult<AssetSummaryResponse>> SearchAsync(AssetSearchCriteria criteria, CancellationToken cancellationToken = default)
    {
        var query = criteria.Query;
        var page = query.Page < 1 ? 1 : query.Page;
        var pageSize = query.PageSize is < 1 or > 200 ? 25 : query.PageSize;

        IQueryable<Asset> source = _db.Assets.AsNoTracking();

        if (!criteria.Scope.IsGlobal)
        {
            var siteIds = criteria.Scope.SiteIds.ToList();
            source = source.Where(a => siteIds.Contains(a.SiteId));
        }

        if (query.SiteId is { } siteId)
        {
            source = source.Where(a => a.SiteId == siteId);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = $"%{EscapeLike(query.Search.Trim())}%";
            source = source.Where(a =>
                EF.Functions.ILike(a.AssetTag, term, "\\") ||
                EF.Functions.ILike(a.Name, term, "\\") ||
                (a.SerialNumber != null && EF.Functions.ILike(a.SerialNumber, term, "\\")) ||
                (a.Barcode != null && EF.Functions.ILike(a.Barcode, term, "\\")) ||
                (a.Manufacturer != null && EF.Functions.ILike(a.Manufacturer, term, "\\")) ||
                (a.Model != null && EF.Functions.ILike(a.Model, term, "\\")));
        }

        if (criteria.CategoryPath is { } categoryPath)
        {
            // The materialised path makes "this category and everything beneath it" a
            // prefix match rather than a recursive query.
            var prefix = categoryPath + AssetCategory.PathSeparator;
            source = source.Where(a => a.Category.Path == categoryPath || a.Category.Path.StartsWith(prefix));
        }

        if (criteria.Location is { } location)
        {
            var (locationSiteId, locationPath) = location;
            var prefix = locationPath + Location.PathSeparator;
            source = source.Where(a =>
                a.SiteId == locationSiteId &&
                a.Location != null &&
                (a.Location.Path == locationPath || a.Location.Path.StartsWith(prefix)));
        }

        if (query.Status is { } status)
        {
            source = source.Where(a => a.Status == status);
        }
        else if (!query.IncludeRetired)
        {
            source = source.Where(a => a.Status != AssetStatus.Retired && a.Status != AssetStatus.Disposed);
        }

        if (query.Criticality is { } criticality)
        {
            source = source.Where(a => a.Criticality == criticality);
        }

        var totalCount = await source.CountAsync(cancellationToken);
        if (totalCount == 0)
        {
            return PagedResult<AssetSummaryResponse>.Empty(page, pageSize);
        }

        var items = await ApplySort(source, query.SortBy, query.SortDescending)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(a => new AssetSummaryResponse
            {
                Id = a.Id,
                AssetTag = a.AssetTag,
                Name = a.Name,
                Status = a.Status,
                Criticality = a.Criticality,
                CategoryId = a.CategoryId,
                CategoryName = a.Category.Name,
                SiteId = a.SiteId,
                SiteCode = a.Site.Code,
                SiteName = a.Site.Name,
                LocationId = a.LocationId,
                LocationName = a.Location != null ? a.Location.Name : null,
                LocationPath = a.Location != null ? a.Location.Path : null,
                Manufacturer = a.Manufacturer,
                Model = a.Model,
                SerialNumber = a.SerialNumber,
                CreatedAtUtc = a.CreatedAtUtc,
                UpdatedAtUtc = a.UpdatedAtUtc
            })
            .ToListAsync(cancellationToken);

        return new PagedResult<AssetSummaryResponse>(items, totalCount, page, pageSize);
    }

    public async Task<IReadOnlyList<AssetLifecycleEventResponse>> ListHistoryAsync(Guid assetId, CancellationToken cancellationToken = default)
    {
        var events = await _db.AssetLifecycleEvents
            .AsNoTracking()
            .Where(e => e.AssetId == assetId)
            .OrderByDescending(e => e.OccurredAtUtc)
            .ThenByDescending(e => e.Id)
            .Select(e => new
            {
                e.Id,
                e.EventType,
                e.OccurredAtUtc,
                e.ActorEmail,
                e.FromSiteId,
                e.ToSiteId,
                e.FromLocationId,
                e.ToLocationId,
                e.FromStatus,
                e.ToStatus,
                e.Notes,
                e.Details
            })
            .ToListAsync(cancellationToken);

        // Names are resolved in one query per kind rather than by joins on every row: an
        // asset's history mentions a handful of distinct sites and locations at most.
        var siteIds = events.SelectMany(e => new[] { e.FromSiteId, e.ToSiteId }).OfType<Guid>().Distinct().ToList();
        var locationIds = events.SelectMany(e => new[] { e.FromLocationId, e.ToLocationId }).OfType<Guid>().Distinct().ToList();

        var siteNames = await _db.Sites.AsNoTracking()
            .Where(s => siteIds.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, s => s.Name, cancellationToken);

        var locationPaths = await _db.Locations.AsNoTracking()
            .Where(l => locationIds.Contains(l.Id))
            .ToDictionaryAsync(l => l.Id, l => l.Path, cancellationToken);

        return events.Select(e => new AssetLifecycleEventResponse
        {
            Id = e.Id,
            EventType = e.EventType,
            OccurredAtUtc = e.OccurredAtUtc,
            ActorEmail = e.ActorEmail,
            FromSiteName = Lookup(siteNames, e.FromSiteId),
            ToSiteName = Lookup(siteNames, e.ToSiteId),
            FromLocationPath = Lookup(locationPaths, e.FromLocationId),
            ToLocationPath = Lookup(locationPaths, e.ToLocationId),
            FromStatus = e.FromStatus,
            ToStatus = e.ToStatus,
            Notes = e.Notes,
            Details = e.Details
        }).ToList();
    }

    public Task<bool> AssetTagExistsAsync(string assetTag, Guid? excludingAssetId, CancellationToken cancellationToken = default) =>
        _db.Assets.AnyAsync(a => a.AssetTag == assetTag && (excludingAssetId == null || a.Id != excludingAssetId.Value), cancellationToken);

    public Task<bool> BarcodeExistsAsync(string barcode, Guid? excludingAssetId, CancellationToken cancellationToken = default) =>
        _db.Assets.AnyAsync(a => a.Barcode == barcode && (excludingAssetId == null || a.Id != excludingAssetId.Value), cancellationToken);

    public async Task<IReadOnlyList<Asset>> ListMaintainableAsync(Guid siteId, string categoryPath, CancellationToken cancellationToken = default)
    {
        var prefix = categoryPath + AssetCategory.PathSeparator;
        return await _db.Assets
            .Where(a => a.SiteId == siteId &&
                        a.Status != AssetStatus.Retired && a.Status != AssetStatus.Disposed &&
                        (a.Category.Path == categoryPath || a.Category.Path.StartsWith(prefix)))
            .OrderBy(a => a.AssetTag)
            .ToListAsync(cancellationToken);
    }

    public Task<bool> HasActiveComponentsAsync(Guid assetId, CancellationToken cancellationToken = default) =>
        _db.Assets.AnyAsync(
            a => a.ParentAssetId == assetId && a.Status != AssetStatus.Retired && a.Status != AssetStatus.Disposed,
            cancellationToken);

    public void SetExpectedVersion(Asset asset, uint version) =>
        _db.Entry(asset).Property(a => a.Version).OriginalValue = version;

    public void Add(Asset asset) => _db.Assets.Add(asset);

    public void AddEvent(AssetLifecycleEvent lifecycleEvent) => _db.AssetLifecycleEvents.Add(lifecycleEvent);

    private static IQueryable<Asset> ApplySort(IQueryable<Asset> source, string? sortBy, bool descending)
    {
        // The tag is unique, so it is the tiebreaker on every other sort and the pages
        // stay stable however many rows share a status.
        IOrderedQueryable<Asset> ordered = (sortBy?.Trim().ToLowerInvariant()) switch
        {
            "name" => descending ? source.OrderByDescending(a => a.Name) : source.OrderBy(a => a.Name),
            "status" => descending ? source.OrderByDescending(a => a.Status) : source.OrderBy(a => a.Status),
            "criticality" => descending ? source.OrderByDescending(a => a.Criticality) : source.OrderBy(a => a.Criticality),
            "createdat" => descending ? source.OrderByDescending(a => a.CreatedAtUtc) : source.OrderBy(a => a.CreatedAtUtc),
            "updatedat" => descending ? source.OrderByDescending(a => a.UpdatedAtUtc) : source.OrderBy(a => a.UpdatedAtUtc),
            _ => descending ? source.OrderByDescending(a => a.AssetTag) : source.OrderBy(a => a.AssetTag)
        };

        return ordered.ThenBy(a => a.AssetTag);
    }

    /// <summary>A search for "50%" means the characters, not "50 followed by anything".</summary>
    private static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

    private static string? Lookup(IReadOnlyDictionary<Guid, string> names, Guid? id) =>
        id is { } key && names.TryGetValue(key, out var name) ? name : null;
}
