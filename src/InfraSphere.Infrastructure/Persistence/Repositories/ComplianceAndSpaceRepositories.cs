using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Compliance;
using InfraSphere.Application.DTOs.Space;
using InfraSphere.Domain.Entities;
using InfraSphere.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace InfraSphere.Infrastructure.Persistence.Repositories;

public sealed class ComplianceRepository : IComplianceRepository
{
    private readonly InfraSphereDbContext _db;

    public ComplianceRepository(InfraSphereDbContext db) => _db = db;

    public Task<ComplianceObligation?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        _db.ComplianceObligations.FirstOrDefaultAsync(o => o.Id == id, cancellationToken);

    public async Task<ObligationDetailResponse?> GetDetailAsync(Guid id, DateOnly today, CancellationToken cancellationToken = default)
    {
        var o = await _db.ComplianceObligations.AsNoTracking()
            .Include(x => x.Site)
            .Include(x => x.Asset)
            .Include(x => x.OwnerUser)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

        if (o is null)
        {
            return null;
        }

        var attestations = await _db.ComplianceAttestations.AsNoTracking()
            .Where(a => a.ObligationId == id)
            .OrderByDescending(a => a.PerformedOn).ThenByDescending(a => a.AttestedAtUtc)
            .Select(a => new
            {
                a.Id,
                a.PerformedOn,
                a.Outcome,
                a.PerformedBy,
                a.EvidenceReference,
                a.Notes,
                a.WorkOrderId,
                WorkOrderNumber = _db.WorkOrders.Where(w => w.Id == a.WorkOrderId).Select(w => (long?)w.Number).FirstOrDefault(),
                a.ActorEmail,
                a.AttestedAtUtc
            })
            .ToListAsync(cancellationToken);

        return new ObligationDetailResponse
        {
            Id = o.Id,
            Code = o.Code,
            Title = o.Title,
            Description = o.Description,
            Regime = o.Regime,
            Reference = o.Reference,
            SiteId = o.SiteId,
            SiteCode = o.Site.Code,
            SiteName = o.Site.Name,
            AssetId = o.AssetId,
            AssetTag = o.Asset?.AssetTag,
            AssetName = o.Asset?.Name,
            OwnerUserId = o.OwnerUserId,
            OwnerName = o.OwnerUser?.FullName,
            IntervalUnit = o.IntervalUnit,
            IntervalValue = o.IntervalValue,
            NextDueOn = o.NextDueOn,
            LastOutcome = o.LastOutcome,
            LastPerformedOn = o.LastPerformedOn,
            Status = o.StatusOn(today),
            IsActive = o.IsActive,
            Attestations = attestations.Select(a => new AttestationResponse
            {
                Id = a.Id,
                PerformedOn = a.PerformedOn,
                Outcome = a.Outcome,
                PerformedBy = a.PerformedBy,
                EvidenceReference = a.EvidenceReference,
                Notes = a.Notes,
                WorkOrderId = a.WorkOrderId,
                WorkOrderReference = a.WorkOrderNumber is { } n ? WorkOrder.FormatNumber(n) : null,
                ActorEmail = a.ActorEmail,
                AttestedAtUtc = a.AttestedAtUtc
            }).ToList()
        };
    }

    public async Task<PagedResult<ObligationSummaryResponse>> SearchAsync(ObligationSearchQuery query, SiteScope scope, DateOnly today, CancellationToken cancellationToken = default)
    {
        var page = query.Page < 1 ? 1 : query.Page;
        var pageSize = query.PageSize is < 1 or > 200 ? 25 : query.PageSize;

        var source = Scoped(scope);

        if (query.SiteId is { } siteId) source = source.Where(o => o.SiteId == siteId);
        if (query.AssetId is { } assetId) source = source.Where(o => o.AssetId == assetId);
        if (!string.IsNullOrWhiteSpace(query.Regime)) source = source.Where(o => o.Regime == query.Regime.Trim());

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = $"%{query.Search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
            source = source.Where(o => EF.Functions.ILike(o.Code, term, "\\") || EF.Functions.ILike(o.Title, term, "\\"));
        }

        source = query.Status is { } status
            ? WithStatus(source, status, today)
            : query.IncludeInactive ? source : source.Where(o => o.IsActive);

        var totalCount = await source.CountAsync(cancellationToken);
        if (totalCount == 0)
        {
            return PagedResult<ObligationSummaryResponse>.Empty(page, pageSize);
        }

        var rows = await source
            .OrderBy(o => o.NextDueOn).ThenBy(o => o.Code)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Include(o => o.Site)
            .Include(o => o.Asset)
            .Include(o => o.OwnerUser)
            .ToListAsync(cancellationToken);

        var items = rows.Select(o => new ObligationSummaryResponse
        {
            Id = o.Id,
            Code = o.Code,
            Title = o.Title,
            Regime = o.Regime,
            SiteId = o.SiteId,
            SiteCode = o.Site.Code,
            AssetId = o.AssetId,
            AssetTag = o.Asset?.AssetTag,
            OwnerName = o.OwnerUser?.FullName,
            IntervalUnit = o.IntervalUnit,
            IntervalValue = o.IntervalValue,
            NextDueOn = o.NextDueOn,
            LastOutcome = o.LastOutcome,
            LastPerformedOn = o.LastPerformedOn,
            Status = o.StatusOn(today)
        }).ToList();

        return new PagedResult<ObligationSummaryResponse>(items, totalCount, page, pageSize);
    }

    public async Task<ComplianceSummaryResponse> SummariseAsync(SiteScope scope, DateOnly today, CancellationToken cancellationToken = default)
    {
        // Obligations number in the hundreds per estate: fetch the few columns status
        // needs and count in memory, using the entity's own rule.
        var rows = await Scoped(scope)
            .Where(o => o.IsActive)
            .Select(o => new { o.SiteId, SiteCode = o.Site.Code, SiteName = o.Site.Name, o.Regime, o.NextDueOn, o.LastOutcome })
            .ToListAsync(cancellationToken);

        ComplianceStatus StatusOf(DateOnly nextDue, AttestationOutcome? last) =>
            new ComplianceObligation { NextDueOn = nextDue, LastOutcome = last, IsActive = true }.StatusOn(today);

        ComplianceCounts Count(IEnumerable<ComplianceStatus> statuses)
        {
            var list = statuses.ToList();
            return new ComplianceCounts
            {
                Total = list.Count,
                Compliant = list.Count(s => s == ComplianceStatus.Compliant),
                DueSoon = list.Count(s => s == ComplianceStatus.DueSoon),
                Overdue = list.Count(s => s == ComplianceStatus.Overdue),
                NonCompliant = list.Count(s => s == ComplianceStatus.NonCompliant)
            };
        }

        var withStatus = rows.Select(r => (Row: r, Status: StatusOf(r.NextDueOn, r.LastOutcome))).ToList();

        return new ComplianceSummaryResponse
        {
            Overall = Count(withStatus.Select(x => x.Status)),
            Sites = withStatus
                .GroupBy(x => (x.Row.SiteId, x.Row.SiteCode, x.Row.SiteName))
                .OrderBy(g => g.Key.SiteCode)
                .Select(g => new SiteComplianceResponse { SiteId = g.Key.SiteId, SiteCode = g.Key.SiteCode, SiteName = g.Key.SiteName, Counts = Count(g.Select(x => x.Status)) })
                .ToList(),
            Regimes = withStatus
                .GroupBy(x => x.Row.Regime)
                .OrderBy(g => g.Key)
                .ToDictionary(g => g.Key, g => Count(g.Select(x => x.Status)))
        };
    }

    public Task<bool> CodeExistsAsync(string code, CancellationToken cancellationToken = default) =>
        _db.ComplianceObligations.AnyAsync(o => o.Code == code, cancellationToken);

    public void Add(ComplianceObligation obligation) => _db.ComplianceObligations.Add(obligation);

    public void AddAttestation(ComplianceAttestation attestation) => _db.ComplianceAttestations.Add(attestation);

    private IQueryable<ComplianceObligation> Scoped(SiteScope scope)
    {
        IQueryable<ComplianceObligation> source = _db.ComplianceObligations.AsNoTracking();
        if (!scope.IsGlobal)
        {
            var siteIds = scope.SiteIds.ToList();
            source = source.Where(o => siteIds.Contains(o.SiteId));
        }

        return source;
    }

    /// <summary><see cref="ComplianceObligation.StatusOn"/>, translated into SQL.</summary>
    private static IQueryable<ComplianceObligation> WithStatus(IQueryable<ComplianceObligation> source, ComplianceStatus status, DateOnly today)
    {
        var soon = today.AddDays(ComplianceObligation.DueSoonDays);
        var failed = (AttestationOutcome?)AttestationOutcome.Fail;
        var active = source.Where(o => o.IsActive);

        return status switch
        {
            ComplianceStatus.Inactive => source.Where(o => !o.IsActive),
            ComplianceStatus.NonCompliant => active.Where(o => o.LastOutcome == failed),
            ComplianceStatus.Overdue => active.Where(o => o.LastOutcome != failed && o.NextDueOn < today),
            ComplianceStatus.DueSoon => active.Where(o => o.LastOutcome != failed && o.NextDueOn >= today && o.NextDueOn <= soon),
            _ => active.Where(o => o.LastOutcome != failed && o.NextDueOn > soon)
        };
    }
}

public sealed class AuditTrailRepository : IAuditTrailRepository
{
    private readonly InfraSphereDbContext _db;

    public AuditTrailRepository(InfraSphereDbContext db) => _db = db;

    public async Task<PagedResult<AuditLogResponse>> SearchAsync(AuditSearchQuery query, CancellationToken cancellationToken = default)
    {
        var page = query.Page < 1 ? 1 : query.Page;
        var pageSize = query.PageSize is < 1 or > 200 ? 50 : query.PageSize;

        IQueryable<AuditLog> source = _db.AuditLogs.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.EventType))
        {
            var prefix = query.EventType.Trim();
            source = source.Where(a => a.EventType.StartsWith(prefix));
        }

        if (!string.IsNullOrWhiteSpace(query.ActorEmail))
        {
            var term = $"%{query.ActorEmail.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
            source = source.Where(a => a.ActorEmail != null && EF.Functions.ILike(a.ActorEmail, term, "\\"));
        }

        if (!string.IsNullOrWhiteSpace(query.EntityType)) source = source.Where(a => a.EntityType == query.EntityType.Trim());
        if (!string.IsNullOrWhiteSpace(query.EntityId)) source = source.Where(a => a.EntityId == query.EntityId.Trim());
        if (query.Succeeded is { } succeeded) source = source.Where(a => a.Succeeded == succeeded);
        if (query.FromUtc is { } from) source = source.Where(a => a.OccurredAtUtc >= from);
        if (query.ToUtc is { } to) source = source.Where(a => a.OccurredAtUtc < to);

        var totalCount = await source.CountAsync(cancellationToken);
        if (totalCount == 0)
        {
            return PagedResult<AuditLogResponse>.Empty(page, pageSize);
        }

        var items = await source
            .OrderByDescending(a => a.OccurredAtUtc).ThenByDescending(a => a.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(a => new AuditLogResponse
            {
                Id = a.Id,
                OccurredAtUtc = a.OccurredAtUtc,
                ActorEmail = a.ActorEmail,
                EventType = a.EventType,
                EntityType = a.EntityType,
                EntityId = a.EntityId,
                Succeeded = a.Succeeded,
                IpAddress = a.IpAddress,
                Details = a.Details
            })
            .ToListAsync(cancellationToken);

        return new PagedResult<AuditLogResponse>(items, totalCount, page, pageSize);
    }
}

public sealed class SpaceRepository : ISpaceRepository
{
    private readonly InfraSphereDbContext _db;

    public SpaceRepository(InfraSphereDbContext db) => _db = db;

    public async Task<IReadOnlyList<WorkspaceResponse>> ListWorkspacesAsync(Guid siteId, string? locationPath, DateOnly today, CancellationToken cancellationToken = default)
    {
        IQueryable<Workspace> source = _db.Workspaces.AsNoTracking().Where(w => w.SiteId == siteId);

        if (locationPath is not null)
        {
            var prefix = locationPath + Location.PathSeparator;
            source = source.Where(w => w.Location.Path == locationPath || w.Location.Path.StartsWith(prefix));
        }

        var workspaces = await source
            .Include(w => w.Site)
            .Include(w => w.Location)
            .OrderBy(w => w.Location.Path).ThenBy(w => w.Code)
            .ToListAsync(cancellationToken);

        var current = await CurrentAllocationsAsync(workspaces.Select(w => w.Id).ToList(), today, cancellationToken);
        return workspaces.Select(w => ToResponse(w, current)).ToList();
    }

    public Task<Workspace?> FindWorkspaceAsync(Guid id, CancellationToken cancellationToken = default) =>
        _db.Workspaces.Include(w => w.Allocations).FirstOrDefaultAsync(w => w.Id == id, cancellationToken);

    public async Task<WorkspaceResponse?> GetWorkspaceAsync(Guid id, DateOnly today, CancellationToken cancellationToken = default)
    {
        var workspace = await _db.Workspaces.AsNoTracking()
            .Include(w => w.Site)
            .Include(w => w.Location)
            .FirstOrDefaultAsync(w => w.Id == id, cancellationToken);

        return workspace is null ? null : ToResponse(workspace, await CurrentAllocationsAsync(new[] { id }, today, cancellationToken));
    }

    public async Task<IReadOnlyList<AllocationResponse>> ListAllocationsAsync(Guid workspaceId, CancellationToken cancellationToken = default) =>
        await Project(_db.SpaceAllocations.AsNoTracking().Where(a => a.WorkspaceId == workspaceId))
            .OrderByDescending(a => a.StartsOn)
            .ToListAsync(cancellationToken);

    public Task<bool> WorkspaceCodeExistsAsync(Guid siteId, string code, CancellationToken cancellationToken = default) =>
        _db.Workspaces.AnyAsync(w => w.SiteId == siteId && w.Code == code, cancellationToken);

    public Task<bool> ReadingExistsAsync(Guid locationId, DateTime observedAtUtc, CancellationToken cancellationToken = default) =>
        _db.OccupancyReadings.AnyAsync(r => r.LocationId == locationId && r.ObservedAtUtc == observedAtUtc, cancellationToken);

    public async Task<UtilisationResponse> GetUtilisationAsync(Guid siteId, DateOnly from, DateOnly to, DateOnly today, CancellationToken cancellationToken = default)
    {
        var start = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var end = to.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

        var locations = await _db.Locations.AsNoTracking()
            .Where(l => l.SiteId == siteId && l.IsActive)
            .Select(l => new { l.Id, l.Path, l.Name })
            .ToListAsync(cancellationToken);

        var workspaces = await _db.Workspaces.AsNoTracking()
            .Where(w => w.SiteId == siteId && w.IsActive)
            .Select(w => new
            {
                w.Id,
                w.Capacity,
                LocationPath = w.Location.Path,
                Allocated = w.Allocations.Any(a => a.StartsOn <= today && (a.EndsOn == null || a.EndsOn >= today))
            })
            .ToListAsync(cancellationToken);

        var readings = await _db.OccupancyReadings.AsNoTracking()
            .Where(r => r.SiteId == siteId && r.ObservedAtUtc >= start && r.ObservedAtUtc < end)
            .GroupBy(r => r.LocationId)
            .Select(g => new { LocationId = g.Key, Count = g.Count(), Average = g.Average(r => (double)r.Occupants), Peak = g.Max(r => r.Occupants) })
            .ToListAsync(cancellationToken);

        var byLocation = readings.ToDictionary(r => r.LocationId);

        static bool Within(string path, string ancestor) =>
            path == ancestor || path.StartsWith(ancestor + Location.PathSeparator, StringComparison.Ordinal);

        static decimal? Percent(double? value, int capacity) =>
            value is { } v && capacity > 0 ? Math.Round((decimal)(100 * v / capacity), 1) : null;

        var rows = locations
            .Select(l =>
            {
                var inside = workspaces.Where(w => Within(w.LocationPath, l.Path)).ToList();
                var capacity = inside.Sum(w => w.Capacity);
                byLocation.TryGetValue(l.Id, out var reading);

                return new LocationUtilisationResponse
                {
                    LocationId = l.Id,
                    LocationPath = l.Path,
                    LocationName = l.Name,
                    Workspaces = inside.Count,
                    Capacity = capacity,
                    AllocatedWorkspaces = inside.Count(w => w.Allocated),
                    Readings = reading?.Count ?? 0,
                    AverageOccupants = reading is null ? null : Math.Round((decimal)reading.Average, 1),
                    PeakOccupants = reading?.Peak,
                    AverageUtilisationPercent = Percent(reading?.Average, capacity),
                    PeakUtilisationPercent = Percent(reading?.Peak, capacity)
                };
            })
            // A location with neither seats nor readings has nothing to say about utilisation.
            .Where(r => r.Capacity > 0 || r.Readings > 0)
            .OrderBy(r => r.LocationPath, StringComparer.Ordinal)
            .ToList();

        return new UtilisationResponse
        {
            SiteId = siteId,
            From = from,
            To = to,
            Capacity = workspaces.Sum(w => w.Capacity),
            Workspaces = workspaces.Count,
            AllocatedWorkspaces = workspaces.Count(w => w.Allocated),
            Locations = rows
        };
    }

    public void AddWorkspace(Workspace workspace) => _db.Workspaces.Add(workspace);

    public void AddAllocation(SpaceAllocation allocation) => _db.SpaceAllocations.Add(allocation);

    public void AddReading(OccupancyReading reading) => _db.OccupancyReadings.Add(reading);

    private async Task<ILookup<Guid, AllocationResponse>> CurrentAllocationsAsync(IReadOnlyCollection<Guid> workspaceIds, DateOnly today, CancellationToken cancellationToken)
    {
        if (workspaceIds.Count == 0)
        {
            return Array.Empty<AllocationResponse>().ToLookup(a => a.WorkspaceId);
        }

        var rows = await Project(_db.SpaceAllocations.AsNoTracking()
                .Where(a => workspaceIds.Contains(a.WorkspaceId) && a.StartsOn <= today && (a.EndsOn == null || a.EndsOn >= today)))
            .ToListAsync(cancellationToken);

        return rows.ToLookup(a => a.WorkspaceId);
    }

    private static IQueryable<AllocationResponse> Project(IQueryable<SpaceAllocation> source) =>
        source.Select(a => new AllocationResponse
        {
            Id = a.Id,
            WorkspaceId = a.WorkspaceId,
            UserId = a.UserId,
            UserName = a.User != null ? a.User.FirstName + " " + a.User.LastName : null,
            Team = a.Team,
            StartsOn = a.StartsOn,
            EndsOn = a.EndsOn,
            Notes = a.Notes
        });

    private static WorkspaceResponse ToResponse(Workspace w, ILookup<Guid, AllocationResponse> current) => new()
    {
        Id = w.Id,
        SiteId = w.SiteId,
        SiteCode = w.Site.Code,
        LocationId = w.LocationId,
        LocationPath = w.Location.Path,
        Code = w.Code,
        Name = w.Name,
        Type = w.Type,
        Capacity = w.Capacity,
        IsActive = w.IsActive,
        CurrentAllocations = current[w.Id].ToList()
    };
}
