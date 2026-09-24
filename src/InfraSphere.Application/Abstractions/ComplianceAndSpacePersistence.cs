using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Compliance;
using InfraSphere.Application.DTOs.Space;
using InfraSphere.Domain.Entities;

namespace InfraSphere.Application.Abstractions;

public interface IComplianceRepository
{
    /// <summary>Tracked, for a change.</summary>
    Task<ComplianceObligation?> FindAsync(Guid id, CancellationToken cancellationToken = default);

    Task<ObligationDetailResponse?> GetDetailAsync(Guid id, DateOnly today, CancellationToken cancellationToken = default);

    Task<PagedResult<ObligationSummaryResponse>> SearchAsync(ObligationSearchQuery query, SiteScope scope, DateOnly today, CancellationToken cancellationToken = default);

    Task<ComplianceSummaryResponse> SummariseAsync(SiteScope scope, DateOnly today, CancellationToken cancellationToken = default);

    Task<bool> CodeExistsAsync(string code, CancellationToken cancellationToken = default);

    void Add(ComplianceObligation obligation);

    void AddAttestation(ComplianceAttestation attestation);
}

public interface IAuditTrailRepository
{
    Task<PagedResult<AuditLogResponse>> SearchAsync(AuditSearchQuery query, CancellationToken cancellationToken = default);
}

public interface ISpaceRepository
{
    Task<IReadOnlyList<WorkspaceResponse>> ListWorkspacesAsync(Guid siteId, string? locationPath, DateOnly today, CancellationToken cancellationToken = default);

    /// <summary>Tracked, with allocations.</summary>
    Task<Workspace?> FindWorkspaceAsync(Guid id, CancellationToken cancellationToken = default);

    Task<WorkspaceResponse?> GetWorkspaceAsync(Guid id, DateOnly today, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AllocationResponse>> ListAllocationsAsync(Guid workspaceId, CancellationToken cancellationToken = default);

    Task<bool> WorkspaceCodeExistsAsync(Guid siteId, string code, CancellationToken cancellationToken = default);

    Task<bool> ReadingExistsAsync(Guid locationId, DateTime observedAtUtc, CancellationToken cancellationToken = default);

    Task<UtilisationResponse> GetUtilisationAsync(Guid siteId, DateOnly from, DateOnly to, DateOnly today, CancellationToken cancellationToken = default);

    void AddWorkspace(Workspace workspace);

    void AddAllocation(SpaceAllocation allocation);

    void AddReading(OccupancyReading reading);
}
