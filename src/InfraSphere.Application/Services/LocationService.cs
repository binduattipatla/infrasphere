using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Assets;
using InfraSphere.Domain.Entities;

namespace InfraSphere.Application.Services;

/// <summary>
/// The tree of places beneath each site: building, floor, zone, room.
/// </summary>
/// <remarks>
/// Every call names its site and is checked against the caller's scope: a location is
/// site-owned data, and a site the caller cannot see answers as if it did not exist. As
/// with categories, a location's parent and code are fixed once created — they are baked
/// into the path of everything beneath it.
/// </remarks>
public sealed class LocationService : ILocationService
{
    /// <summary>Mirrors the column length of <c>locations.path</c>.</summary>
    private const int MaxPathLength = 600;

    private readonly ILocationRepository _locations;
    private readonly ISiteRepository _sites;
    private readonly ISiteScopeProvider _scope;
    private readonly IUnitOfWork _unitOfWork;

    public LocationService(ILocationRepository locations, ISiteRepository sites, ISiteScopeProvider scope, IUnitOfWork unitOfWork)
    {
        _locations = locations;
        _sites = sites;
        _scope = scope;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result<IReadOnlyList<LocationResponse>>> ListAsync(Guid siteId, bool includeInactive, CancellationToken cancellationToken = default)
    {
        var siteCheck = await FindSiteInScopeAsync(siteId, cancellationToken);
        if (!siteCheck.Succeeded)
        {
            return Result<IReadOnlyList<LocationResponse>>.NotFound(siteCheck.Code!, siteCheck.Message!);
        }

        var locations = await _locations.ListBySiteAsync(siteId, includeInactive, cancellationToken);
        return Result<IReadOnlyList<LocationResponse>>.Success(locations.Select(ToResponse).ToList());
    }

    public async Task<Result<LocationResponse>> CreateAsync(Guid siteId, CreateLocationRequest request, CancellationToken cancellationToken = default)
    {
        var siteCheck = await FindSiteInScopeAsync(siteId, cancellationToken);
        if (!siteCheck.Succeeded)
        {
            return Result<LocationResponse>.NotFound(siteCheck.Code!, siteCheck.Message!);
        }

        var code = request.Code.Trim().ToUpperInvariant();

        Location? parent = null;
        if (request.ParentLocationId is { } parentId)
        {
            parent = await _locations.FindByIdAsync(parentId, cancellationToken);

            // A parent in another site is reported as missing rather than as a mismatch:
            // from this site's point of view, it is.
            if (parent is null || parent.SiteId != siteId)
            {
                return Result<LocationResponse>.NotFound(ErrorCodes.LocationNotFound, "The parent location does not exist in this site.");
            }

            if (!parent.IsActive)
            {
                return Result<LocationResponse>.Invalid(
                    ErrorCodes.LocationInactive,
                    "The parent location is inactive. Reactivate it before adding to it.",
                    new Dictionary<string, string[]> { ["parentLocationId"] = new[] { "This location is inactive." } });
            }
        }

        if (await _locations.CodeExistsAsync(siteId, code, cancellationToken))
        {
            return Result<LocationResponse>.Conflict(ErrorCodes.LocationCodeAlreadyInUse, $"This site already has a location with code {code}.");
        }

        var path = Location.BuildPath(parent, code);
        if (path.Length > MaxPathLength)
        {
            return Result<LocationResponse>.Invalid(
                ErrorCodes.PathTooLong,
                "The location tree is too deep at this point. Use a shorter code or a shallower parent.");
        }

        var location = new Location
        {
            Id = Guid.NewGuid(),
            SiteId = siteId,
            ParentLocationId = parent?.Id,
            Type = request.Type,
            Code = code,
            Name = request.Name.Trim(),
            Path = path,
            Depth = parent is null ? 0 : parent.Depth + 1,
            GrossAreaSqFt = request.GrossAreaSqFt,
            IsActive = true
        };

        _locations.Add(location);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result<LocationResponse>.Success(ToResponse(location));
    }

    public async Task<Result<LocationResponse>> UpdateAsync(Guid siteId, Guid id, UpdateLocationRequest request, CancellationToken cancellationToken = default)
    {
        var siteCheck = await FindSiteInScopeAsync(siteId, cancellationToken);
        if (!siteCheck.Succeeded)
        {
            return Result<LocationResponse>.NotFound(siteCheck.Code!, siteCheck.Message!);
        }

        var location = await _locations.FindByIdAsync(id, cancellationToken);
        if (location is null || location.SiteId != siteId)
        {
            return Result<LocationResponse>.NotFound(ErrorCodes.LocationNotFound, "That location does not exist in this site.");
        }

        location.Type = request.Type;
        location.Name = request.Name.Trim();
        location.GrossAreaSqFt = request.GrossAreaSqFt;
        location.IsActive = request.IsActive;

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result<LocationResponse>.Success(ToResponse(location));
    }

    private async Task<Result> FindSiteInScopeAsync(Guid siteId, CancellationToken cancellationToken)
    {
        var scope = await _scope.GetCurrentAsync(cancellationToken);
        var site = scope.Includes(siteId) ? await _sites.FindByIdAsync(siteId, cancellationToken) : null;

        return site is null
            ? Result.NotFound(ErrorCodes.SiteNotFound, "That site does not exist.")
            : Result.Success();
    }

    private static LocationResponse ToResponse(Location location) => new()
    {
        Id = location.Id,
        SiteId = location.SiteId,
        ParentLocationId = location.ParentLocationId,
        Type = location.Type,
        Code = location.Code,
        Name = location.Name,
        Path = location.Path,
        Depth = location.Depth,
        GrossAreaSqFt = location.GrossAreaSqFt,
        IsActive = location.IsActive
    };
}
