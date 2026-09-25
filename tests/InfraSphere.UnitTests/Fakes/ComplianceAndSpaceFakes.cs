using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Compliance;
using InfraSphere.Application.DTOs.Space;
using InfraSphere.Domain.Entities;

namespace InfraSphere.UnitTests.Fakes;

public sealed class FakeComplianceStore
{
    public List<ComplianceObligation> Obligations { get; } = new();

    public List<ComplianceAttestation> Attestations { get; } = new();

    public List<Workspace> Workspaces { get; } = new();

    public List<SpaceAllocation> Allocations { get; } = new();

    public List<OccupancyReading> Readings { get; } = new();
}

public sealed class FakeComplianceRepository : IComplianceRepository
{
    private readonly FakeComplianceStore _store;

    public FakeComplianceRepository(FakeComplianceStore store) => _store = store;

    public Task<ComplianceObligation?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Obligations.FirstOrDefault(o => o.Id == id));

    public Task<ObligationDetailResponse?> GetDetailAsync(Guid id, DateOnly today, CancellationToken cancellationToken = default)
    {
        var o = _store.Obligations.FirstOrDefault(x => x.Id == id);
        return Task.FromResult(o is null ? null : new ObligationDetailResponse
        {
            Id = o.Id,
            Code = o.Code,
            Title = o.Title,
            SiteId = o.SiteId,
            AssetId = o.AssetId,
            NextDueOn = o.NextDueOn,
            LastOutcome = o.LastOutcome,
            LastPerformedOn = o.LastPerformedOn,
            Status = o.StatusOn(today),
            IsActive = o.IsActive,
            Attestations = _store.Attestations.Where(a => a.ObligationId == id)
                .Select(a => new AttestationResponse { Id = a.Id, Outcome = a.Outcome, PerformedOn = a.PerformedOn, WorkOrderId = a.WorkOrderId })
                .ToList()
        });
    }

    public Task<PagedResult<ObligationSummaryResponse>> SearchAsync(ObligationSearchQuery query, SiteScope scope, DateOnly today, CancellationToken cancellationToken = default)
    {
        var all = _store.Obligations
            .Where(o => scope.Includes(o.SiteId))
            .Where(o => query.Status is not { } status || o.StatusOn(today) == status)
            .Select(o => new ObligationSummaryResponse { Id = o.Id, Code = o.Code, SiteId = o.SiteId, Status = o.StatusOn(today) })
            .ToList();

        return Task.FromResult(new PagedResult<ObligationSummaryResponse>(all, all.Count, 1, Math.Max(all.Count, 1)));
    }

    public Task<ComplianceSummaryResponse> SummariseAsync(SiteScope scope, DateOnly today, CancellationToken cancellationToken = default) =>
        Task.FromResult(new ComplianceSummaryResponse());

    public Task<bool> CodeExistsAsync(string code, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Obligations.Any(o => o.Code == code));

    public void Add(ComplianceObligation obligation) => _store.Obligations.Add(obligation);

    public void AddAttestation(ComplianceAttestation attestation) => _store.Attestations.Add(attestation);
}

public sealed class FakeAuditTrailRepository : IAuditTrailRepository
{
    public Task<PagedResult<AuditLogResponse>> SearchAsync(AuditSearchQuery query, CancellationToken cancellationToken = default) =>
        Task.FromResult(PagedResult<AuditLogResponse>.Empty(1, 50));
}

public sealed class FakeSpaceRepository : ISpaceRepository
{
    private readonly FakeComplianceStore _store;
    private readonly FakeAssetStore _assets;

    public FakeSpaceRepository(FakeComplianceStore store, FakeAssetStore assets)
    {
        _store = store;
        _assets = assets;
    }

    public Task<IReadOnlyList<WorkspaceResponse>> ListWorkspacesAsync(Guid siteId, string? locationPath, DateOnly today, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<WorkspaceResponse>>(_store.Workspaces
            .Where(w => w.SiteId == siteId)
            .Where(w => locationPath is null || Path(w).StartsWith(locationPath, StringComparison.Ordinal))
            .Select(w => ToResponse(w, today))
            .ToList());

    public Task<Workspace?> FindWorkspaceAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Workspaces.FirstOrDefault(w => w.Id == id));

    public Task<WorkspaceResponse?> GetWorkspaceAsync(Guid id, DateOnly today, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Workspaces.Where(w => w.Id == id).Select(w => ToResponse(w, today)).FirstOrDefault());

    public Task<IReadOnlyList<AllocationResponse>> ListAllocationsAsync(Guid workspaceId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<AllocationResponse>>(_store.Allocations.Where(a => a.WorkspaceId == workspaceId).Select(ToResponse).ToList());

    public Task<bool> WorkspaceCodeExistsAsync(Guid siteId, string code, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Workspaces.Any(w => w.SiteId == siteId && w.Code == code));

    public Task<bool> ReadingExistsAsync(Guid locationId, DateTime observedAtUtc, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Readings.Any(r => r.LocationId == locationId && r.ObservedAtUtc == observedAtUtc));

    public Task<UtilisationResponse> GetUtilisationAsync(Guid siteId, DateOnly from, DateOnly to, DateOnly today, CancellationToken cancellationToken = default) =>
        Task.FromResult(new UtilisationResponse { SiteId = siteId, From = from, To = to });

    public void AddWorkspace(Workspace workspace) => _store.Workspaces.Add(workspace);

    public void AddAllocation(SpaceAllocation allocation) => _store.Allocations.Add(allocation);

    public void AddReading(OccupancyReading reading) => _store.Readings.Add(reading);

    private string Path(Workspace w) => _assets.Locations.First(l => l.Id == w.LocationId).Path;

    private WorkspaceResponse ToResponse(Workspace w, DateOnly today) => new()
    {
        Id = w.Id,
        SiteId = w.SiteId,
        LocationId = w.LocationId,
        LocationPath = Path(w),
        Code = w.Code,
        Name = w.Name,
        Type = w.Type,
        Capacity = w.Capacity,
        IsActive = w.IsActive,
        CurrentAllocations = w.Allocations.Where(a => a.IsCurrentOn(today)).Select(ToResponse).ToList()
    };

    private static AllocationResponse ToResponse(SpaceAllocation a) => new()
    {
        Id = a.Id,
        WorkspaceId = a.WorkspaceId,
        UserId = a.UserId,
        Team = a.Team,
        StartsOn = a.StartsOn,
        EndsOn = a.EndsOn
    };
}
