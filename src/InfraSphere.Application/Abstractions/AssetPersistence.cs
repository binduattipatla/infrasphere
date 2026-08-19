using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Assets;
using InfraSphere.Domain.Entities;

namespace InfraSphere.Application.Abstractions;

public interface IAssetCategoryRepository
{
    /// <summary>Tracked, for an edit.</summary>
    Task<AssetCategory?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>The whole tree, ordered by path. Categories number in the hundreds at most.</summary>
    Task<IReadOnlyList<AssetCategory>> ListAsync(bool includeInactive, CancellationToken cancellationToken = default);

    Task<bool> CodeExistsAsync(string code, CancellationToken cancellationToken = default);

    void Add(AssetCategory category);
}

public interface ILocationRepository
{
    /// <summary>Tracked, for an edit.</summary>
    Task<Location?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>One site's tree, ordered by path.</summary>
    Task<IReadOnlyList<Location>> ListBySiteAsync(Guid siteId, bool includeInactive, CancellationToken cancellationToken = default);

    Task<bool> CodeExistsAsync(Guid siteId, string code, CancellationToken cancellationToken = default);

    void Add(Location location);
}

public interface IAssetRepository
{
    /// <summary>Tracked, for a change.</summary>
    Task<Asset?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<AssetDetailResponse?> GetDetailAsync(Guid id, CancellationToken cancellationToken = default);

    Task<PagedResult<AssetSummaryResponse>> SearchAsync(AssetSearchCriteria criteria, CancellationToken cancellationToken = default);

    /// <summary>Newest first.</summary>
    Task<IReadOnlyList<AssetLifecycleEventResponse>> ListHistoryAsync(Guid assetId, CancellationToken cancellationToken = default);

    Task<bool> AssetTagExistsAsync(string assetTag, Guid? excludingAssetId, CancellationToken cancellationToken = default);

    Task<bool> BarcodeExistsAsync(string barcode, Guid? excludingAssetId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Assets at the site in the category or beneath it that can still be maintained, for
    /// a plan that targets a whole category. Tracked.
    /// </summary>
    Task<IReadOnlyList<Asset>> ListMaintainableAsync(Guid siteId, string categoryPath, CancellationToken cancellationToken = default);

    /// <summary>Whether any component of this asset is still in service — not retired or disposed.</summary>
    Task<bool> HasActiveComponentsAsync(Guid assetId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Tells the persistence layer which version of the row the caller was editing, so a
    /// save over a newer one fails with a concurrency conflict instead of overwriting it.
    /// </summary>
    void SetExpectedVersion(Asset asset, uint version);

    void Add(Asset asset);

    /// <summary>Appends to the asset's history. Committed with the change it describes.</summary>
    void AddEvent(AssetLifecycleEvent lifecycleEvent);
}
