using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Maintenance;
using InfraSphere.Domain.Entities;

namespace InfraSphere.Application.Abstractions;

public interface IWorkOrderRepository
{
    /// <summary>Tracked, with its tasks, for a change.</summary>
    Task<WorkOrder?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Everything the detail page shows except <c>AvailableActions</c>, which the service works out.</summary>
    Task<WorkOrderDetailResponse?> GetDetailAsync(Guid id, DateTime utcNow, CancellationToken cancellationToken = default);

    Task<PagedResult<WorkOrderSummaryResponse>> SearchAsync(WorkOrderSearchCriteria criteria, CancellationToken cancellationToken = default);

    /// <summary>Whether a plan has already raised a job for this asset and due date.</summary>
    Task<bool> ExistsForPlanAsync(Guid planId, Guid assetId, DateOnly plannedFor, CancellationToken cancellationToken = default);

    void SetExpectedVersion(WorkOrder workOrder, uint version);

    void Add(WorkOrder workOrder);

    void AddLog(WorkOrderLog log);

    void AddApproval(WorkOrderApproval approval);
}

public interface IMaintenancePlanRepository
{
    /// <summary>Tracked, with tasks and site, for a change or for generation.</summary>
    Task<MaintenancePlan?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<MaintenancePlanResponse?> GetResponseAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MaintenancePlanResponse>> ListAsync(SiteScope scope, Guid? siteId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Active plans in scope whose next due date, less their lead time, is on or before
    /// <paramref name="latestDate"/>. Tracked, with tasks and site.
    /// </summary>
    Task<IReadOnlyList<MaintenancePlan>> ListDueAsync(DateOnly latestDate, SiteScope scope, CancellationToken cancellationToken = default);

    void Add(MaintenancePlan plan);

    /// <summary>Replaces the plan's checklist.</summary>
    void ReplaceTasks(MaintenancePlan plan, IReadOnlyList<string> tasks);
}

/// <summary>Who can be given maintenance work at a site.</summary>
public interface IAssigneeDirectory
{
    /// <summary>
    /// Active users holding <c>maintenance.complete</c> who can act at the site — assigned
    /// to it, or holding global scope. Vendor users are not listed; they are reached
    /// through their vendor.
    /// </summary>
    Task<IReadOnlyList<AssigneeResponse>> ListForSiteAsync(Guid siteId, CancellationToken cancellationToken = default);

    Task<bool> CanBeAssignedAsync(Guid userId, Guid siteId, CancellationToken cancellationToken = default);
}

/// <summary>
/// The vendor side of maintenance: which vendor the caller works for, and whether a vendor
/// may be given work. Vendor users see only their own company's work — the row-level scope
/// the module analysis calls the sharpest access-control requirement in the platform.
/// </summary>
public interface IVendorAccess
{
    /// <summary>The vendor the caller is a contact of, when they sign in as one. Null for staff.</summary>
    Task<Guid?> GetCallerVendorIdAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether work may be assigned to the vendor now: it exists, is active, and its
    /// insurance has not lapsed. Succeeds with the vendor's name.
    /// </summary>
    Task<Result<string>> CheckAssignableAsync(Guid vendorId, DateTime utcNow, CancellationToken cancellationToken = default);

    /// <summary>The contracted targets for this job, if the vendor has a contract covering it.</summary>
    Task<ServiceLevelTarget?> FindServiceLevelAsync(Guid vendorId, Guid siteId, Domain.Enums.WorkOrderPriority priority, DateTime utcNow, CancellationToken cancellationToken = default);
}

/// <summary>A contracted response and resolution target, and the contract it comes from.</summary>
public sealed record ServiceLevelTarget(string ContractReference, int ResponseMinutes, int ResolutionMinutes);
