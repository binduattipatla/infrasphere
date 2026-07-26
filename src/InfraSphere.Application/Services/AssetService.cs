using System.Text.Json;
using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Assets;
using InfraSphere.Domain.Constants;
using InfraSphere.Domain.Entities;
using InfraSphere.Domain.Enums;

namespace InfraSphere.Application.Services;

/// <summary>
/// The asset register: registration, edits, status, moves and retirement.
/// </summary>
/// <remarks>
/// Three rules run through every method.
/// <list type="bullet">
/// <item><b>Scope.</b> An asset at a site the caller cannot see is reported as not found,
/// so scope does not leak what exists elsewhere. A write that names an out-of-scope site
/// is refused with <see cref="ErrorCodes.SiteOutOfScope"/>.</item>
/// <item><b>History.</b> Every change appends an <see cref="AssetLifecycleEvent"/> in the
/// same unit of work, so the timeline can never disagree with the record.</item>
/// <item><b>Nothing is deleted.</b> Retirement and disposal are statuses; a retired asset
/// is read-only.</item>
/// </list>
/// </remarks>
public sealed class AssetService : IAssetService
{
    /// <summary>Assemblies are shallow; this bounds the cycle check against corrupt data.</summary>
    private const int MaxAssemblyDepth = 32;

    private readonly IAssetRepository _assets;
    private readonly IAssetCategoryRepository _categories;
    private readonly ILocationRepository _locations;
    private readonly ISiteRepository _sites;
    private readonly ISiteScopeProvider _scope;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IDateTimeProvider _clock;
    private readonly IAuditLogger _audit;
    private readonly ICurrentUser _currentUser;

    public AssetService(
        IAssetRepository assets,
        IAssetCategoryRepository categories,
        ILocationRepository locations,
        ISiteRepository sites,
        ISiteScopeProvider scope,
        IUnitOfWork unitOfWork,
        IDateTimeProvider clock,
        IAuditLogger audit,
        ICurrentUser currentUser)
    {
        _assets = assets;
        _categories = categories;
        _locations = locations;
        _sites = sites;
        _scope = scope;
        _unitOfWork = unitOfWork;
        _clock = clock;
        _audit = audit;
        _currentUser = currentUser;
    }

    // -----------------------------------------------------------------
    // Reads
    // -----------------------------------------------------------------

    public async Task<Result<PagedResult<AssetSummaryResponse>>> SearchAsync(AssetSearchQuery query, CancellationToken cancellationToken = default)
    {
        var scope = await _scope.GetCurrentAsync(cancellationToken);
        var empty = Result<PagedResult<AssetSummaryResponse>>.Success(PagedResult<AssetSummaryResponse>.Empty(query.Page, query.PageSize));

        // A filter naming something the caller cannot see yields nothing, not an error:
        // the answer to "assets at a site you have no access to" is genuinely none.
        if (query.SiteId is { } siteId && !scope.Includes(siteId))
        {
            return empty;
        }

        string? categoryPath = null;
        if (query.CategoryId is { } categoryId)
        {
            var category = await _categories.FindByIdAsync(categoryId, cancellationToken);
            if (category is null)
            {
                return empty;
            }

            categoryPath = category.Path;
        }

        (Guid, string)? location = null;
        if (query.LocationId is { } locationId)
        {
            var found = await _locations.FindByIdAsync(locationId, cancellationToken);
            if (found is null || !scope.Includes(found.SiteId))
            {
                return empty;
            }

            location = (found.SiteId, found.Path);
        }

        var page = await _assets.SearchAsync(
            new AssetSearchCriteria { Query = query, Scope = scope, CategoryPath = categoryPath, Location = location },
            cancellationToken);

        return Result<PagedResult<AssetSummaryResponse>>.Success(page);
    }

    public async Task<Result<AssetDetailResponse>> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var scope = await _scope.GetCurrentAsync(cancellationToken);
        var detail = await _assets.GetDetailAsync(id, cancellationToken);

        return detail is null || !scope.Includes(detail.SiteId)
            ? NotFound<AssetDetailResponse>()
            : Result<AssetDetailResponse>.Success(detail);
    }

    public async Task<Result<IReadOnlyList<AssetLifecycleEventResponse>>> GetHistoryAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var asset = await FindInScopeAsync(id, cancellationToken);
        if (asset is null)
        {
            return NotFound<IReadOnlyList<AssetLifecycleEventResponse>>();
        }

        var history = await _assets.ListHistoryAsync(id, cancellationToken);
        return Result<IReadOnlyList<AssetLifecycleEventResponse>>.Success(history);
    }

    // -----------------------------------------------------------------
    // Registration and edit
    // -----------------------------------------------------------------

    public async Task<Result<AssetDetailResponse>> CreateAsync(CreateAssetRequest request, CancellationToken cancellationToken = default)
    {
        var scope = await _scope.GetCurrentAsync(cancellationToken);
        if (!scope.Includes(request.SiteId))
        {
            return OutOfScope<AssetDetailResponse>();
        }

        var site = await _sites.FindByIdAsync(request.SiteId, cancellationToken);
        if (site is null)
        {
            return Result<AssetDetailResponse>.NotFound(ErrorCodes.SiteNotFound, "That site does not exist.");
        }

        if (!site.IsActive)
        {
            return Invalid<AssetDetailResponse>(ErrorCodes.SiteInactive, "siteId", "This site is inactive and cannot receive new assets.");
        }

        var initialStatus = request.InitialStatus ?? AssetStatus.Planned;
        if (initialStatus is not (AssetStatus.Planned or AssetStatus.InService))
        {
            return Invalid<AssetDetailResponse>(
                ErrorCodes.InvalidStatusTransition,
                "initialStatus",
                "A new asset starts as Planned or InService. Change its status after registering it.");
        }

        var fields = await ValidateFieldsAsync(request, existing: null, request.SiteId, cancellationToken);
        if (!fields.Succeeded)
        {
            return Result<AssetDetailResponse>.FailureFrom(fields);
        }

        var category = fields.Value!;

        Location? location = null;
        if (request.LocationId is { } locationId)
        {
            var placement = await ResolveLocationAsync(locationId, request.SiteId, cancellationToken);
            if (!placement.Succeeded)
            {
                return Result<AssetDetailResponse>.FailureFrom(placement);
            }

            location = placement.Value;
        }

        var now = _clock.UtcNow;

        var asset = new Asset
        {
            Id = Guid.NewGuid(),
            SiteId = request.SiteId,
            LocationId = location?.Id,
            Status = initialStatus,
            Criticality = request.Criticality ?? category.DefaultCriticality ?? AssetCriticality.Medium,
            CommissionedOn = request.CommissionedOn ?? (initialStatus == AssetStatus.InService ? Today(now) : null)
        };

        ApplyFields(asset, request);

        _assets.Add(asset);

        _assets.AddEvent(NewEvent(asset, AssetLifecycleEventType.Registered, now, e =>
            {
                e.ToSiteId = asset.SiteId;
                e.ToLocationId = asset.LocationId;
                e.ToStatus = asset.Status;
            }));

        _audit.Write(new AuditEntry
        {
            EventType = AuditEvents.AssetRegistered,
            UserId = _currentUser.UserId,
            ActorEmail = _currentUser.Email,
            EntityType = nameof(Asset),
            EntityId = asset.Id.ToString(),
            Details = new Dictionary<string, object?> { ["assetTag"] = asset.AssetTag, ["siteId"] = asset.SiteId }
        });

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return await ReloadAsync(asset.Id, cancellationToken);
    }

    public async Task<Result<AssetDetailResponse>> UpdateAsync(Guid id, UpdateAssetRequest request, CancellationToken cancellationToken = default)
    {
        var asset = await FindInScopeAsync(id, cancellationToken);
        if (asset is null)
        {
            return NotFound<AssetDetailResponse>();
        }

        if (asset.IsRetired)
        {
            return RetiredIsReadOnly<AssetDetailResponse>();
        }

        // Checked here as well as by the database: the database catches the race between
        // two saves, this catches the common case of editing a page left open for an hour,
        // and says so before any other validation noise.
        var version = request.Version!.Value;
        if (asset.Version != version)
        {
            return Result<AssetDetailResponse>.Conflict(
                ErrorCodes.ConcurrentUpdate,
                "Someone else has changed this asset since you opened it. Reload it and make your change again.");
        }

        _assets.SetExpectedVersion(asset, version);

        var fields = await ValidateFieldsAsync(request, asset, asset.SiteId, cancellationToken);
        if (!fields.Succeeded)
        {
            return Result<AssetDetailResponse>.FailureFrom(fields);
        }

        var before = Snapshot(asset);

        ApplyFields(asset, request);
        asset.Criticality = request.Criticality ?? asset.Criticality;
        asset.CommissionedOn = request.CommissionedOn;

        var changed = Snapshot(asset)
            .Where(pair => !Equals(pair.Value, before[pair.Key]))
            .Select(pair => pair.Key)
            .ToList();

        if (changed.Count == 0)
        {
            return await ReloadAsync(asset.Id, cancellationToken);
        }

        _assets.AddEvent(NewEvent(asset, AssetLifecycleEventType.Updated, _clock.UtcNow, e => e.Details = JsonSerializer.Serialize(new { changed })));

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return await ReloadAsync(asset.Id, cancellationToken);
    }

    // -----------------------------------------------------------------
    // Status, moves and retirement
    // -----------------------------------------------------------------

    public async Task<Result<AssetDetailResponse>> ChangeStatusAsync(Guid id, ChangeAssetStatusRequest request, CancellationToken cancellationToken = default)
    {
        var asset = await FindInScopeAsync(id, cancellationToken);
        if (asset is null)
        {
            return NotFound<AssetDetailResponse>();
        }

        if (asset.IsRetired)
        {
            return RetiredIsReadOnly<AssetDetailResponse>();
        }

        if (!Asset.OperationalStatuses.Contains(request.Status))
        {
            return Invalid<AssetDetailResponse>(
                ErrorCodes.InvalidStatusTransition,
                "status",
                "Status must be InService, UnderMaintenance or OutOfService. Retirement and disposal have their own endpoints.");
        }

        if (!asset.CanChangeStatusTo(request.Status))
        {
            return Result<AssetDetailResponse>.Conflict(ErrorCodes.InvalidStatusTransition, $"The asset is already {asset.Status}.");
        }

        var now = _clock.UtcNow;
        var from = asset.Status;
        var commissioned = asset.ChangeStatus(request.Status, Today(now));

        _assets.AddEvent(NewEvent(asset, commissioned ? AssetLifecycleEventType.Commissioned : AssetLifecycleEventType.StatusChanged, now, e =>
            {
                e.FromStatus = from;
                e.ToStatus = asset.Status;
                e.Notes = Clean(request.Notes);
            }));

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return await ReloadAsync(asset.Id, cancellationToken);
    }

    public async Task<Result<AssetDetailResponse>> MoveAsync(Guid id, MoveAssetRequest request, CancellationToken cancellationToken = default)
    {
        var asset = await FindInScopeAsync(id, cancellationToken);
        if (asset is null)
        {
            return NotFound<AssetDetailResponse>();
        }

        if (asset.IsRetired)
        {
            return RetiredIsReadOnly<AssetDetailResponse>();
        }

        var scope = await _scope.GetCurrentAsync(cancellationToken);
        if (!scope.Includes(request.SiteId))
        {
            return OutOfScope<AssetDetailResponse>();
        }

        var isTransfer = request.SiteId != asset.SiteId;

        if (isTransfer)
        {
            var site = await _sites.FindByIdAsync(request.SiteId, cancellationToken);
            if (site is null)
            {
                return Result<AssetDetailResponse>.NotFound(ErrorCodes.SiteNotFound, "That site does not exist.");
            }

            if (!site.IsActive)
            {
                return Invalid<AssetDetailResponse>(ErrorCodes.SiteInactive, "siteId", "This site is inactive and cannot receive assets.");
            }

            // An assembly moves as a whole or not at all. A component left behind in the
            // old site, or carried off without its parent, would be visible to one site's
            // staff and attached to equipment only another site's staff can see.
            if (asset.ParentAssetId is not null)
            {
                return Result<AssetDetailResponse>.Conflict(
                    ErrorCodes.InvalidParentAsset,
                    "This asset is a component of another asset. Detach it before transferring it to another site.");
            }

            if (await _assets.HasActiveComponentsAsync(asset.Id, cancellationToken))
            {
                return Result<AssetDetailResponse>.Conflict(
                    ErrorCodes.HasActiveComponents,
                    "This asset has components in service. Detach or retire them before transferring it to another site.");
            }
        }

        Location? location = null;
        if (request.LocationId is { } locationId)
        {
            var placement = await ResolveLocationAsync(locationId, request.SiteId, cancellationToken);
            if (!placement.Succeeded)
            {
                return Result<AssetDetailResponse>.FailureFrom(placement);
            }

            location = placement.Value;
        }

        if (!isTransfer && asset.LocationId == location?.Id)
        {
            return Result<AssetDetailResponse>.Invalid(ErrorCodes.NoChange, "The asset is already there.");
        }

        var now = _clock.UtcNow;
        var fromSite = asset.SiteId;
        var fromLocation = asset.LocationId;

        // Site and location change together, in one UPDATE: the composite foreign key
        // refuses any intermediate state where the location belongs to the other site.
        asset.SiteId = request.SiteId;
        asset.LocationId = location?.Id;

        _assets.AddEvent(NewEvent(asset, isTransfer ? AssetLifecycleEventType.Transferred : AssetLifecycleEventType.Relocated, now, e =>
            {
                e.FromSiteId = fromSite;
                e.ToSiteId = asset.SiteId;
                e.FromLocationId = fromLocation;
                e.ToLocationId = asset.LocationId;
                e.Notes = Clean(request.Notes);
            }));

        if (isTransfer)
        {
            _audit.Write(new AuditEntry
            {
                EventType = AuditEvents.AssetTransferred,
                UserId = _currentUser.UserId,
                ActorEmail = _currentUser.Email,
                EntityType = nameof(Asset),
                EntityId = asset.Id.ToString(),
                Details = new Dictionary<string, object?> { ["fromSiteId"] = fromSite, ["toSiteId"] = asset.SiteId }
            });
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return await ReloadAsync(asset.Id, cancellationToken);
    }

    public async Task<Result<AssetDetailResponse>> RetireAsync(Guid id, RetireAssetRequest request, CancellationToken cancellationToken = default)
    {
        var asset = await FindInScopeAsync(id, cancellationToken);
        if (asset is null)
        {
            return NotFound<AssetDetailResponse>();
        }

        if (asset.IsRetired)
        {
            return Result<AssetDetailResponse>.Conflict(ErrorCodes.AssetAlreadyRetired, "This asset has already been retired.");
        }

        if (await _assets.HasActiveComponentsAsync(asset.Id, cancellationToken))
        {
            return Result<AssetDetailResponse>.Conflict(
                ErrorCodes.HasActiveComponents,
                "This asset has components still in service. Retire or detach them first.");
        }

        var now = _clock.UtcNow;
        var from = asset.Status;

        asset.Retire(now, request.Reason);

        _assets.AddEvent(NewEvent(asset, AssetLifecycleEventType.Retired, now, e =>
            {
                e.FromStatus = from;
                e.ToStatus = asset.Status;
                e.Notes = asset.RetirementReason;
            }));

        WriteAudit(AuditEvents.AssetRetired, asset);

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return await ReloadAsync(asset.Id, cancellationToken);
    }

    public async Task<Result<AssetDetailResponse>> DisposeAsync(Guid id, RetireAssetRequest request, CancellationToken cancellationToken = default)
    {
        var asset = await FindInScopeAsync(id, cancellationToken);
        if (asset is null)
        {
            return NotFound<AssetDetailResponse>();
        }

        if (asset.Status == AssetStatus.Disposed)
        {
            return Result<AssetDetailResponse>.Conflict(ErrorCodes.AssetAlreadyDisposed, "This asset has already been disposed of.");
        }

        if (await _assets.HasActiveComponentsAsync(asset.Id, cancellationToken))
        {
            return Result<AssetDetailResponse>.Conflict(
                ErrorCodes.HasActiveComponents,
                "This asset has components still in service. Retire or detach them first.");
        }

        var now = _clock.UtcNow;
        var from = asset.Status;
        var wasRetired = asset.IsRetired;

        asset.MarkDisposed(now, request.Reason);

        // Disposing of an asset still in service retires it in the same step; the
        // timeline shows both, so "when did it leave service" has an answer.
        if (!wasRetired)
        {
            _assets.AddEvent(NewEvent(asset, AssetLifecycleEventType.Retired, now, e =>
                {
                    e.FromStatus = from;
                    e.ToStatus = AssetStatus.Retired;
                    e.Notes = asset.RetirementReason;
                }));
        }

        _assets.AddEvent(NewEvent(asset, AssetLifecycleEventType.Disposed, now, e =>
            {
                e.FromStatus = wasRetired ? from : AssetStatus.Retired;
                e.ToStatus = AssetStatus.Disposed;
                e.Notes = Clean(request.Reason);
            }));

        WriteAudit(AuditEvents.AssetDisposed, asset);

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return await ReloadAsync(asset.Id, cancellationToken);
    }

    // -----------------------------------------------------------------
    // Validation shared by registration and edit
    // -----------------------------------------------------------------

    /// <summary>
    /// Checks the descriptive fields against the data: tag and barcode uniqueness, the
    /// category, the parent assembly, and the currency rule. Returns the category, which
    /// registration needs for the default criticality.
    /// </summary>
    private async Task<Result<AssetCategory>> ValidateFieldsAsync(AssetFieldsRequest request, Asset? existing, Guid siteId, CancellationToken cancellationToken)
    {
        var tag = NormalizeTag(request.AssetTag);
        if (await _assets.AssetTagExistsAsync(tag, existing?.Id, cancellationToken))
        {
            return Result<AssetCategory>.Conflict(ErrorCodes.AssetTagAlreadyInUse, $"Asset tag {tag} is already in use.");
        }

        var barcode = Clean(request.Barcode);
        if (barcode is not null && await _assets.BarcodeExistsAsync(barcode, existing?.Id, cancellationToken))
        {
            return Result<AssetCategory>.Conflict(ErrorCodes.BarcodeAlreadyInUse, "That barcode is already on another asset.");
        }

        var category = await _categories.FindByIdAsync(request.CategoryId, cancellationToken);
        if (category is null)
        {
            return Result<AssetCategory>.NotFound(ErrorCodes.CategoryNotFound, "That category does not exist.");
        }

        // An inactive category may stay on an asset that already has it; it is only
        // withheld from new choices.
        if (!category.IsActive && existing?.CategoryId != category.Id)
        {
            return Invalid<AssetCategory>(ErrorCodes.CategoryInactive, "categoryId", "This category is inactive and cannot be chosen.");
        }

        if (request.PurchaseCost is not null && string.IsNullOrWhiteSpace(request.CurrencyCode))
        {
            return Invalid<AssetCategory>(ErrorCodes.CurrencyRequired, "currencyCode", "Give the currency of the purchase cost.");
        }

        if (request.ParentAssetId is { } parentId && parentId != existing?.ParentAssetId)
        {
            var parentCheck = await ValidateParentAsync(parentId, existing?.Id, siteId, cancellationToken);
            if (!parentCheck.Succeeded)
            {
                return Result<AssetCategory>.FailureFrom(parentCheck);
            }
        }

        return Result<AssetCategory>.Success(category);
    }

    /// <summary>
    /// The parent must exist, be at the same site, be in service, and not be the asset
    /// itself or one of its own components. The database stops an asset being its own
    /// parent; only this walk stops A → B → A.
    /// </summary>
    private async Task<Result> ValidateParentAsync(Guid parentId, Guid? assetId, Guid siteId, CancellationToken cancellationToken)
    {
        static Result Fail(string message) =>
            Result.Invalid(ErrorCodes.InvalidParentAsset, message, new Dictionary<string, string[]> { ["parentAssetId"] = new[] { message } });

        if (parentId == assetId)
        {
            return Fail("An asset cannot be a component of itself.");
        }

        var parent = await _assets.FindByIdAsync(parentId, cancellationToken);
        if (parent is null || parent.SiteId != siteId)
        {
            return Fail("The parent asset must be an asset at the same site.");
        }

        if (parent.IsRetired)
        {
            return Fail("The parent asset has been retired.");
        }

        if (assetId is null)
        {
            return Result.Success();
        }

        var cursor = parent;
        for (var depth = 0; cursor?.ParentAssetId is { } next && depth < MaxAssemblyDepth; depth++)
        {
            if (next == assetId)
            {
                return Fail("That asset is one of this asset's own components.");
            }

            cursor = await _assets.FindByIdAsync(next, cancellationToken);
        }

        return Result.Success();
    }

    private async Task<Result<Location>> ResolveLocationAsync(Guid locationId, Guid siteId, CancellationToken cancellationToken)
    {
        var location = await _locations.FindByIdAsync(locationId, cancellationToken);
        if (location is null)
        {
            return Result<Location>.NotFound(ErrorCodes.LocationNotFound, "That location does not exist.");
        }

        if (location.SiteId != siteId)
        {
            return Invalid<Location>(ErrorCodes.LocationInOtherSite, "locationId", "The location is in a different site from the asset.");
        }

        if (!location.IsActive)
        {
            return Invalid<Location>(ErrorCodes.LocationInactive, "locationId", "This location is inactive.");
        }

        return Result<Location>.Success(location);
    }

    private static void ApplyFields(Asset asset, AssetFieldsRequest request)
    {
        asset.AssetTag = NormalizeTag(request.AssetTag);
        asset.Name = request.Name.Trim();
        asset.Description = Clean(request.Description);
        asset.CategoryId = request.CategoryId;
        asset.ParentAssetId = request.ParentAssetId;
        asset.Manufacturer = Clean(request.Manufacturer);
        asset.Model = Clean(request.Model);
        asset.SerialNumber = Clean(request.SerialNumber);
        asset.Barcode = Clean(request.Barcode);
        asset.PurchaseDate = request.PurchaseDate;
        asset.PurchaseCost = request.PurchaseCost;
        asset.CurrencyCode = request.PurchaseCost is null ? Clean(request.CurrencyCode)?.ToUpperInvariant() : request.CurrencyCode!.Trim().ToUpperInvariant();
        asset.WarrantyExpiresOn = request.WarrantyExpiresOn;
        asset.ExpectedLifeMonths = request.ExpectedLifeMonths;
        asset.Notes = Clean(request.Notes);
    }

    /// <summary>The editable fields by their API name, for working out what an update changed.</summary>
    private static Dictionary<string, object?> Snapshot(Asset asset) => new()
    {
        ["assetTag"] = asset.AssetTag,
        ["name"] = asset.Name,
        ["description"] = asset.Description,
        ["categoryId"] = asset.CategoryId,
        ["parentAssetId"] = asset.ParentAssetId,
        ["criticality"] = asset.Criticality,
        ["manufacturer"] = asset.Manufacturer,
        ["model"] = asset.Model,
        ["serialNumber"] = asset.SerialNumber,
        ["barcode"] = asset.Barcode,
        ["purchaseDate"] = asset.PurchaseDate,
        ["purchaseCost"] = asset.PurchaseCost,
        ["currencyCode"] = asset.CurrencyCode,
        ["commissionedOn"] = asset.CommissionedOn,
        ["warrantyExpiresOn"] = asset.WarrantyExpiresOn,
        ["expectedLifeMonths"] = asset.ExpectedLifeMonths,
        ["notes"] = asset.Notes
    };

    // -----------------------------------------------------------------
    // Helpers
    // -----------------------------------------------------------------

    private async Task<Asset?> FindInScopeAsync(Guid id, CancellationToken cancellationToken)
    {
        var asset = await _assets.FindByIdAsync(id, cancellationToken);
        if (asset is null)
        {
            return null;
        }

        var scope = await _scope.GetCurrentAsync(cancellationToken);
        return scope.Includes(asset.SiteId) ? asset : null;
    }

    private AssetLifecycleEvent NewEvent(Asset asset, AssetLifecycleEventType type, DateTime now, Action<AssetLifecycleEvent>? configure = null)
    {
        var lifecycleEvent = new AssetLifecycleEvent
        {
            AssetId = asset.Id,
            EventType = type,
            OccurredAtUtc = now,
            PerformedByUserId = _currentUser.UserId,
            ActorEmail = _currentUser.Email
        };

        configure?.Invoke(lifecycleEvent);
        return lifecycleEvent;
    }

    private void WriteAudit(string eventType, Asset asset) =>
        _audit.Write(new AuditEntry
        {
            EventType = eventType,
            UserId = _currentUser.UserId,
            ActorEmail = _currentUser.Email,
            EntityType = nameof(Asset),
            EntityId = asset.Id.ToString(),
            Details = new Dictionary<string, object?> { ["assetTag"] = asset.AssetTag, ["reason"] = asset.RetirementReason }
        });

    private async Task<Result<AssetDetailResponse>> ReloadAsync(Guid id, CancellationToken cancellationToken)
    {
        var detail = await _assets.GetDetailAsync(id, cancellationToken);
        return detail is null ? NotFound<AssetDetailResponse>() : Result<AssetDetailResponse>.Success(detail);
    }

    private static Result<T> NotFound<T>() =>
        Result<T>.NotFound(ErrorCodes.AssetNotFound, "That asset does not exist.");

    private static Result<T> OutOfScope<T>() =>
        Result<T>.Forbidden(ErrorCodes.SiteOutOfScope, "You do not have access to that site.");

    private static Result<T> RetiredIsReadOnly<T>() =>
        Result<T>.Conflict(ErrorCodes.AssetIsRetired, "This asset has been retired. Its record is kept as history and can no longer be changed.");

    private static Result<T> Invalid<T>(string code, string field, string message) =>
        Result<T>.Invalid(code, message, new Dictionary<string, string[]> { [field] = new[] { message } });

    private static DateOnly Today(DateTime utcNow) => DateOnly.FromDateTime(utcNow);

    private static string NormalizeTag(string tag) => tag.Trim().ToUpperInvariant();

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
