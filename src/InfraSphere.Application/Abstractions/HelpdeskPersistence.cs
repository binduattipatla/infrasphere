using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Helpdesk;
using InfraSphere.Domain.Entities;
using InfraSphere.Domain.Enums;

namespace InfraSphere.Application.Abstractions;

public interface IServiceRequestRepository
{
    /// <summary>Tracked, for a change.</summary>
    Task<ServiceRequest?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>The detail, with every comment. The service removes internal ones for a requester.</summary>
    Task<ServiceRequestDetailResponse?> GetDetailAsync(Guid id, DateTime utcNow, CancellationToken cancellationToken = default);

    Task<PagedResult<ServiceRequestSummaryResponse>> SearchAsync(ServiceRequestSearchCriteria criteria, CancellationToken cancellationToken = default);

    /// <summary>Resolved tickets whose resolution is older than <paramref name="resolvedBeforeUtc"/>. Tracked.</summary>
    Task<IReadOnlyList<ServiceRequest>> ListResolvedBeforeAsync(DateTime resolvedBeforeUtc, int limit, CancellationToken cancellationToken = default);

    void Add(ServiceRequest request);

    void AddComment(RequestComment comment);
}

public interface IHelpdeskConfigurationRepository
{
    Task<RequestCategory?> FindCategoryAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RequestCategory>> ListCategoriesAsync(bool includeInactive, CancellationToken cancellationToken = default);

    Task<bool> CategoryCodeExistsAsync(string code, Guid? excludingId, CancellationToken cancellationToken = default);

    void AddCategory(RequestCategory category);

    /// <summary>The category's own policy for the priority, else the estate-wide default for it.</summary>
    Task<SlaPolicy?> FindPolicyAsync(Guid categoryId, WorkOrderPriority priority, CancellationToken cancellationToken = default);

    Task<SlaPolicy?> FindPolicyByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SlaPolicyResponse>> ListPoliciesAsync(CancellationToken cancellationToken = default);

    Task<bool> PolicyExistsAsync(Guid? categoryId, WorkOrderPriority priority, Guid? excludingId, CancellationToken cancellationToken = default);

    void AddPolicy(SlaPolicy policy);

    void RemovePolicy(SlaPolicy policy);
}

/// <summary>Who can take helpdesk tickets at a site.</summary>
public interface IHelpdeskAgentDirectory
{
    /// <summary>Active users holding <c>helpdesk.resolve</c> who can act at the site.</summary>
    Task<IReadOnlyList<DTOs.Maintenance.AssigneeResponse>> ListForSiteAsync(Guid siteId, CancellationToken cancellationToken = default);

    Task<bool> CanBeAssignedAsync(Guid userId, Guid siteId, CancellationToken cancellationToken = default);
}

/// <summary>
/// The other half of escalation: a work order raised from a ticket resolves that ticket
/// when the work is completed. Maintenance calls this; Helpdesk implements it.
/// </summary>
public interface IServiceRequestLink
{
    Task ResolveFromWorkOrderAsync(Guid serviceRequestId, string workOrderReference, string? completionNotes, DateTime utcNow, CancellationToken cancellationToken = default);
}
