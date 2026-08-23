using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Assets;
using InfraSphere.Domain.Entities;
using InfraSphere.Domain.Enums;

namespace InfraSphere.UnitTests.Fakes;

/// <summary>
/// In-memory asset master: categories, locations, assets and their history. Sites come
/// from the shared <see cref="FakeStore"/>, as they do in the real database.
/// </summary>
public sealed class FakeAssetStore
{
    public FakeAssetStore(FakeStore store) => Store = store;

    public FakeStore Store { get; }

    public List<AssetCategory> Categories { get; } = new();

    public List<Location> Locations { get; } = new();

    public List<Asset> Assets { get; } = new();

    public List<AssetLifecycleEvent> Events { get; } = new();

    /// <summary>The versions callers said they were editing, by asset.</summary>
    public Dictionary<Guid, uint> ExpectedVersions { get; } = new();
}

public sealed class FakeAssetCategoryRepository : IAssetCategoryRepository
{
    private readonly FakeAssetStore _store;

    public FakeAssetCategoryRepository(FakeAssetStore store) => _store = store;

    public Task<AssetCategory?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Categories.FirstOrDefault(c => c.Id == id));

    public Task<IReadOnlyList<AssetCategory>> ListAsync(bool includeInactive, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<AssetCategory>>(
            _store.Categories.Where(c => includeInactive || c.IsActive).OrderBy(c => c.Path, StringComparer.Ordinal).ToList());

    public Task<bool> CodeExistsAsync(string code, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Categories.Any(c => c.Code == code));

    public void Add(AssetCategory category) => _store.Categories.Add(category);
}

public sealed class FakeLocationRepository : ILocationRepository
{
    private readonly FakeAssetStore _store;

    public FakeLocationRepository(FakeAssetStore store) => _store = store;

    public Task<Location?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Locations.FirstOrDefault(l => l.Id == id));

    public Task<IReadOnlyList<Location>> ListBySiteAsync(Guid siteId, bool includeInactive, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Location>>(
            _store.Locations
                .Where(l => l.SiteId == siteId && (includeInactive || l.IsActive))
                .OrderBy(l => l.Path, StringComparer.Ordinal)
                .ToList());

    public Task<bool> CodeExistsAsync(Guid siteId, string code, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Locations.Any(l => l.SiteId == siteId && l.Code == code));

    public void Add(Location location) => _store.Locations.Add(location);
}

public sealed class FakeAssetRepository : IAssetRepository
{
    private readonly FakeAssetStore _store;

    public FakeAssetRepository(FakeAssetStore store) => _store = store;

    public Task<Asset?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Assets.FirstOrDefault(a => a.Id == id));

    public Task<AssetDetailResponse?> GetDetailAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var asset = _store.Assets.FirstOrDefault(a => a.Id == id);
        if (asset is null)
        {
            return Task.FromResult<AssetDetailResponse?>(null);
        }

        var category = _store.Categories.First(c => c.Id == asset.CategoryId);
        var site = _store.Store.Sites.First(s => s.Id == asset.SiteId);
        var location = _store.Locations.FirstOrDefault(l => l.Id == asset.LocationId);
        var parent = _store.Assets.FirstOrDefault(a => a.Id == asset.ParentAssetId);

        return Task.FromResult<AssetDetailResponse?>(new AssetDetailResponse
        {
            Id = asset.Id,
            AssetTag = asset.AssetTag,
            Name = asset.Name,
            Description = asset.Description,
            Status = asset.Status,
            Criticality = asset.Criticality,
            CategoryId = category.Id,
            CategoryName = category.Name,
            CategoryPath = category.Path,
            SiteId = site.Id,
            SiteCode = site.Code,
            SiteName = site.Name,
            LocationId = location?.Id,
            LocationName = location?.Name,
            LocationPath = location?.Path,
            ParentAsset = parent is null ? null : Reference(parent),
            Components = _store.Assets.Where(a => a.ParentAssetId == asset.Id).Select(Reference).ToList(),
            Manufacturer = asset.Manufacturer,
            Model = asset.Model,
            SerialNumber = asset.SerialNumber,
            Barcode = asset.Barcode,
            PurchaseDate = asset.PurchaseDate,
            PurchaseCost = asset.PurchaseCost,
            CurrencyCode = asset.CurrencyCode,
            CommissionedOn = asset.CommissionedOn,
            WarrantyExpiresOn = asset.WarrantyExpiresOn,
            ExpectedLifeMonths = asset.ExpectedLifeMonths,
            RetiredAtUtc = asset.RetiredAtUtc,
            RetirementReason = asset.RetirementReason,
            DisposedAtUtc = asset.DisposedAtUtc,
            Notes = asset.Notes,
            Version = asset.Version
        });
    }

    public Task<PagedResult<AssetSummaryResponse>> SearchAsync(AssetSearchCriteria criteria, CancellationToken cancellationToken = default)
    {
        var query = criteria.Query;
        IEnumerable<Asset> source = _store.Assets.Where(a => criteria.Scope.Includes(a.SiteId));

        if (query.SiteId is { } siteId)
        {
            source = source.Where(a => a.SiteId == siteId);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            source = source.Where(a =>
                a.AssetTag.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                a.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (a.SerialNumber?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        if (criteria.CategoryPath is { } path)
        {
            source = source.Where(a =>
            {
                var categoryPath = _store.Categories.First(c => c.Id == a.CategoryId).Path;
                return categoryPath == path || categoryPath.StartsWith(path + AssetCategory.PathSeparator, StringComparison.Ordinal);
            });
        }

        if (criteria.Location is { } location)
        {
            source = source.Where(a =>
            {
                var placed = _store.Locations.FirstOrDefault(l => l.Id == a.LocationId);
                return placed is not null && placed.SiteId == location.SiteId &&
                       (placed.Path == location.Path || placed.Path.StartsWith(location.Path + Location.PathSeparator, StringComparison.Ordinal));
            });
        }

        if (query.Status is { } status)
        {
            source = source.Where(a => a.Status == status);
        }
        else if (!query.IncludeRetired)
        {
            source = source.Where(a => !a.IsRetired);
        }

        if (query.Criticality is { } criticality)
        {
            source = source.Where(a => a.Criticality == criticality);
        }

        var all = source.OrderBy(a => a.AssetTag, StringComparer.Ordinal).ToList();
        var items = all
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(a => new AssetSummaryResponse
            {
                Id = a.Id,
                AssetTag = a.AssetTag,
                Name = a.Name,
                Status = a.Status,
                Criticality = a.Criticality,
                CategoryId = a.CategoryId,
                SiteId = a.SiteId
            })
            .ToList();

        return Task.FromResult(new PagedResult<AssetSummaryResponse>(items, all.Count, query.Page, query.PageSize));
    }

    public Task<IReadOnlyList<AssetLifecycleEventResponse>> ListHistoryAsync(Guid assetId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<AssetLifecycleEventResponse>>(
            _store.Events
                .Where(e => e.AssetId == assetId)
                .OrderByDescending(e => e.OccurredAtUtc)
                .ThenByDescending(e => e.Id)
                .Select(e => new AssetLifecycleEventResponse
                {
                    Id = e.Id,
                    EventType = e.EventType,
                    OccurredAtUtc = e.OccurredAtUtc,
                    ActorEmail = e.ActorEmail,
                    FromStatus = e.FromStatus,
                    ToStatus = e.ToStatus,
                    Notes = e.Notes,
                    Details = e.Details
                })
                .ToList());

    public Task<bool> AssetTagExistsAsync(string assetTag, Guid? excludingAssetId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Assets.Any(a => a.AssetTag == assetTag && a.Id != excludingAssetId));

    public Task<bool> BarcodeExistsAsync(string barcode, Guid? excludingAssetId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Assets.Any(a => a.Barcode == barcode && a.Id != excludingAssetId));

    public Task<IReadOnlyList<Asset>> ListMaintainableAsync(Guid siteId, string categoryPath, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Asset>>(_store.Assets
            .Where(a => a.SiteId == siteId && a.CanBeMaintained)
            .Where(a =>
            {
                var path = _store.Categories.First(c => c.Id == a.CategoryId).Path;
                return path == categoryPath || path.StartsWith(categoryPath + AssetCategory.PathSeparator, StringComparison.Ordinal);
            })
            .OrderBy(a => a.AssetTag, StringComparer.Ordinal)
            .ToList());

    public Task<bool> HasActiveComponentsAsync(Guid assetId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Assets.Any(a => a.ParentAssetId == assetId && !a.IsRetired));

    public void SetExpectedVersion(Asset asset, uint version) => _store.ExpectedVersions[asset.Id] = version;

    public void Add(Asset asset) => _store.Assets.Add(asset);

    public void AddEvent(AssetLifecycleEvent lifecycleEvent)
    {
        // The database assigns ids from a sequence; the fake does the same so "newest
        // first" has a tiebreaker within one timestamp.
        lifecycleEvent.Id = _store.Events.Count + 1;
        _store.Events.Add(lifecycleEvent);
    }

    private static AssetReference Reference(Asset asset) =>
        new() { Id = asset.Id, AssetTag = asset.AssetTag, Name = asset.Name, Status = asset.Status };
}
