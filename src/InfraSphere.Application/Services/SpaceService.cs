using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Space;
using InfraSphere.Domain.Constants;
using InfraSphere.Domain.Entities;

namespace InfraSphere.Application.Services;

/// <summary>
/// Workspaces, who is allocated to them, and how full the building actually is.
/// </summary>
/// <remarks>
/// Built on the location tree from Assets: a workspace sits in a location, and utilisation
/// for a location includes everything beneath it. Site-scoped throughout.
/// </remarks>
public sealed class SpaceService : ISpaceService
{
    private const int MaxReportDays = 366;

    private readonly ISpaceRepository _space;
    private readonly ILocationRepository _locations;
    private readonly ISiteRepository _sites;
    private readonly IUserRepository _users;
    private readonly ISiteScopeProvider _scope;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IDateTimeProvider _clock;
    private readonly IAuditLogger _audit;
    private readonly ICurrentUser _currentUser;

    public SpaceService(
        ISpaceRepository space,
        ILocationRepository locations,
        ISiteRepository sites,
        IUserRepository users,
        ISiteScopeProvider scope,
        IUnitOfWork unitOfWork,
        IDateTimeProvider clock,
        IAuditLogger audit,
        ICurrentUser currentUser)
    {
        _space = space;
        _locations = locations;
        _sites = sites;
        _users = users;
        _scope = scope;
        _unitOfWork = unitOfWork;
        _clock = clock;
        _audit = audit;
        _currentUser = currentUser;
    }

    private DateOnly Today => DateOnly.FromDateTime(_clock.UtcNow);

    public async Task<Result<IReadOnlyList<WorkspaceResponse>>> ListWorkspacesAsync(Guid siteId, Guid? locationId, CancellationToken cancellationToken = default)
    {
        if (!await InScopeAsync(siteId, cancellationToken))
        {
            return Result<IReadOnlyList<WorkspaceResponse>>.NotFound(ErrorCodes.SiteNotFound, "That site does not exist.");
        }

        string? path = null;
        if (locationId is { } id)
        {
            var location = await _locations.FindByIdAsync(id, cancellationToken);
            if (location is null || location.SiteId != siteId)
            {
                return Result<IReadOnlyList<WorkspaceResponse>>.NotFound(ErrorCodes.LocationNotFound, "That location does not exist in this site.");
            }

            path = location.Path;
        }

        return Result<IReadOnlyList<WorkspaceResponse>>.Success(await _space.ListWorkspacesAsync(siteId, path, Today, cancellationToken));
    }

    public async Task<Result<WorkspaceResponse>> GetWorkspaceAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var workspace = await _space.GetWorkspaceAsync(id, Today, cancellationToken);
        return workspace is null || !await InScopeAsync(workspace.SiteId, cancellationToken)
            ? WorkspaceNotFound()
            : Result<WorkspaceResponse>.Success(workspace);
    }

    public async Task<Result<IReadOnlyList<AllocationResponse>>> ListAllocationsAsync(Guid workspaceId, CancellationToken cancellationToken = default)
    {
        var workspace = await FindInScopeAsync(workspaceId, cancellationToken);
        return workspace is null
            ? Result<IReadOnlyList<AllocationResponse>>.NotFound(ErrorCodes.WorkspaceNotFound, "That workspace does not exist.")
            : Result<IReadOnlyList<AllocationResponse>>.Success(await _space.ListAllocationsAsync(workspaceId, cancellationToken));
    }

    public async Task<Result<WorkspaceResponse>> CreateWorkspaceAsync(CreateWorkspaceRequest request, CancellationToken cancellationToken = default)
    {
        if (!await InScopeAsync(request.SiteId, cancellationToken))
        {
            return Result<WorkspaceResponse>.Forbidden(ErrorCodes.SiteOutOfScope, "You do not have access to that site.");
        }

        if (await _sites.FindByIdAsync(request.SiteId, cancellationToken) is null)
        {
            return Result<WorkspaceResponse>.NotFound(ErrorCodes.SiteNotFound, "That site does not exist.");
        }

        var code = request.Code.Trim().ToUpperInvariant();
        if (await _space.WorkspaceCodeExistsAsync(request.SiteId, code, cancellationToken))
        {
            return Result<WorkspaceResponse>.Conflict(ErrorCodes.WorkspaceCodeAlreadyInUse, $"This site already has a workspace {code}.");
        }

        var locationCheck = await CheckLocationAsync(request.LocationId, request.SiteId, cancellationToken);
        if (locationCheck is not null)
        {
            return locationCheck;
        }

        var workspace = new Workspace { Id = Guid.NewGuid(), SiteId = request.SiteId, Code = code, IsActive = true };
        Apply(workspace, request);
        _space.AddWorkspace(workspace);

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await ReloadAsync(workspace.Id, cancellationToken);
    }

    public async Task<Result<WorkspaceResponse>> UpdateWorkspaceAsync(Guid id, UpdateWorkspaceRequest request, CancellationToken cancellationToken = default)
    {
        var workspace = await FindInScopeAsync(id, cancellationToken);
        if (workspace is null)
        {
            return WorkspaceNotFound();
        }

        var locationCheck = await CheckLocationAsync(request.LocationId, workspace.SiteId, cancellationToken);
        if (locationCheck is not null)
        {
            return locationCheck;
        }

        Apply(workspace, request);
        workspace.IsActive = request.IsActive;

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await ReloadAsync(workspace.Id, cancellationToken);
    }

    public async Task<Result<WorkspaceResponse>> AllocateAsync(Guid workspaceId, AllocateWorkspaceRequest request, CancellationToken cancellationToken = default)
    {
        var workspace = await FindInScopeAsync(workspaceId, cancellationToken);
        if (workspace is null)
        {
            return WorkspaceNotFound();
        }

        if (!workspace.IsActive)
        {
            return Result<WorkspaceResponse>.Conflict(ErrorCodes.WorkspaceInactive, "This workspace is out of use.");
        }

        var team = string.IsNullOrWhiteSpace(request.Team) ? null : request.Team.Trim();
        if (request.UserId is null && team is null)
        {
            return Result<WorkspaceResponse>.Invalid(ErrorCodes.AllocationHolderRequired, "Allocate to a person, a team, or both.",
                new Dictionary<string, string[]> { ["userId"] = new[] { "Choose a person or name a team." } });
        }

        if (request.EndsOn is { } end && end < request.StartsOn)
        {
            return Result<WorkspaceResponse>.Invalid(ErrorCodes.InvalidDateRange, "The allocation ends before it starts.",
                new Dictionary<string, string[]> { ["endsOn"] = new[] { "Must be on or after the start." } });
        }

        if (request.UserId is { } userId && await _users.FindByIdAsync(userId, cancellationToken) is null)
        {
            return Result<WorkspaceResponse>.Invalid(ErrorCodes.UserNotFound, "That person does not exist.",
                new Dictionary<string, string[]> { ["userId"] = new[] { "That person does not exist." } });
        }

        // A workspace seats as many as its capacity at once: one for a desk, ten for a
        // team office. Overlapping allocations beyond that are a double booking.
        var overlapping = workspace.Allocations.Count(a => a.Overlaps(request.StartsOn, request.EndsOn));
        if (overlapping >= workspace.Capacity)
        {
            return Result<WorkspaceResponse>.Conflict(ErrorCodes.WorkspaceFull,
                workspace.Capacity == 1
                    ? "This workspace is already allocated for some of those dates."
                    : $"This workspace already has {overlapping} allocations for some of those dates, and seats {workspace.Capacity}.");
        }

        var allocation = new SpaceAllocation
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspace.Id,
            UserId = request.UserId,
            Team = team,
            StartsOn = request.StartsOn,
            EndsOn = request.EndsOn,
            Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
            CreatedAtUtc = _clock.UtcNow
        };

        workspace.Allocations.Add(allocation);
        _space.AddAllocation(allocation);

        Audit(AuditEvents.WorkspaceAllocated, workspace, new()
        {
            ["workspace"] = workspace.Code,
            ["userId"] = request.UserId,
            ["team"] = team,
            ["startsOn"] = request.StartsOn.ToString("yyyy-MM-dd"),
            ["endsOn"] = request.EndsOn?.ToString("yyyy-MM-dd")
        });

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await ReloadAsync(workspace.Id, cancellationToken);
    }

    public async Task<Result<WorkspaceResponse>> EndAllocationAsync(Guid workspaceId, Guid allocationId, EndAllocationRequest request, CancellationToken cancellationToken = default)
    {
        var workspace = await FindInScopeAsync(workspaceId, cancellationToken);
        var allocation = workspace?.Allocations.FirstOrDefault(a => a.Id == allocationId);
        if (workspace is null || allocation is null)
        {
            return Result<WorkspaceResponse>.NotFound(ErrorCodes.AllocationNotFound, "That allocation does not exist.");
        }

        var endsOn = request.EndsOn ?? Today;
        if (endsOn < allocation.StartsOn)
        {
            return Result<WorkspaceResponse>.Invalid(ErrorCodes.InvalidDateRange, "An allocation cannot end before it starts.",
                new Dictionary<string, string[]> { ["endsOn"] = new[] { "Must be on or after the start." } });
        }

        allocation.EndsOn = endsOn;

        Audit(AuditEvents.WorkspaceReleased, workspace, new() { ["workspace"] = workspace.Code, ["endsOn"] = endsOn.ToString("yyyy-MM-dd") });

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await ReloadAsync(workspace.Id, cancellationToken);
    }

    public async Task<Result> RecordOccupancyAsync(RecordOccupancyRequest request, CancellationToken cancellationToken = default)
    {
        var location = await _locations.FindByIdAsync(request.LocationId, cancellationToken);
        if (location is null || !await InScopeAsync(location.SiteId, cancellationToken))
        {
            return Result.NotFound(ErrorCodes.LocationNotFound, "That location does not exist.");
        }

        var observedAt = DateTime.SpecifyKind(request.ObservedAtUtc, DateTimeKind.Utc);
        if (observedAt > _clock.UtcNow.AddMinutes(5))
        {
            return Result.Invalid(ErrorCodes.InvalidRequest, "A reading cannot be from the future.",
                new Dictionary<string, string[]> { ["observedAtUtc"] = new[] { "Must not be in the future." } });
        }

        if (await _space.ReadingExistsAsync(location.Id, observedAt, cancellationToken))
        {
            return Result.Conflict(ErrorCodes.DuplicateReading, "There is already a reading for that location at that moment.");
        }

        _space.AddReading(new OccupancyReading
        {
            SiteId = location.SiteId,
            LocationId = location.Id,
            ObservedAtUtc = observedAt,
            Occupants = request.Occupants,
            Source = request.Source,
            RecordedByUserId = _currentUser.UserId,
            CreatedAtUtc = _clock.UtcNow
        });

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result<UtilisationResponse>> GetUtilisationAsync(Guid siteId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken = default)
    {
        if (!await InScopeAsync(siteId, cancellationToken))
        {
            return Result<UtilisationResponse>.NotFound(ErrorCodes.SiteNotFound, "That site does not exist.");
        }

        var end = to ?? Today;
        var start = from ?? end.AddDays(-30);
        if (end < start || end.DayNumber - start.DayNumber > MaxReportDays)
        {
            return Result<UtilisationResponse>.Invalid(ErrorCodes.InvalidDateRange, $"Choose a period of up to {MaxReportDays} days that ends after it starts.");
        }

        return Result<UtilisationResponse>.Success(await _space.GetUtilisationAsync(siteId, start, end, Today, cancellationToken));
    }

    private async Task<Result<WorkspaceResponse>?> CheckLocationAsync(Guid locationId, Guid siteId, CancellationToken cancellationToken)
    {
        var location = await _locations.FindByIdAsync(locationId, cancellationToken);
        if (location is null || location.SiteId != siteId)
        {
            return Result<WorkspaceResponse>.Invalid(ErrorCodes.LocationInOtherSite, "The location must be in the workspace's site.",
                new Dictionary<string, string[]> { ["locationId"] = new[] { "Choose a location in this site." } });
        }

        return location.IsActive
            ? null
            : Result<WorkspaceResponse>.Invalid(ErrorCodes.LocationInactive, "That location is inactive.",
                new Dictionary<string, string[]> { ["locationId"] = new[] { "This location is inactive." } });
    }

    private async Task<bool> InScopeAsync(Guid siteId, CancellationToken cancellationToken) =>
        (await _scope.GetCurrentAsync(cancellationToken)).Includes(siteId);

    private async Task<Workspace?> FindInScopeAsync(Guid id, CancellationToken cancellationToken)
    {
        var workspace = await _space.FindWorkspaceAsync(id, cancellationToken);
        return workspace is not null && await InScopeAsync(workspace.SiteId, cancellationToken) ? workspace : null;
    }

    private static void Apply(Workspace workspace, WorkspaceFieldsRequest request)
    {
        workspace.LocationId = request.LocationId;
        workspace.Name = request.Name.Trim();
        workspace.Type = request.Type;
        workspace.Capacity = request.Capacity;
    }

    private void Audit(string eventType, Workspace workspace, Dictionary<string, object?> details) =>
        _audit.Write(new AuditEntry
        {
            EventType = eventType,
            UserId = _currentUser.UserId,
            ActorEmail = _currentUser.Email,
            EntityType = nameof(Workspace),
            EntityId = workspace.Id.ToString(),
            Details = details
        });

    private async Task<Result<WorkspaceResponse>> ReloadAsync(Guid id, CancellationToken cancellationToken)
    {
        var workspace = await _space.GetWorkspaceAsync(id, Today, cancellationToken);
        return workspace is null ? WorkspaceNotFound() : Result<WorkspaceResponse>.Success(workspace);
    }

    private static Result<WorkspaceResponse> WorkspaceNotFound() =>
        Result<WorkspaceResponse>.NotFound(ErrorCodes.WorkspaceNotFound, "That workspace does not exist.");
}
