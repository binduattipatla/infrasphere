using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Maintenance;
using InfraSphere.Domain.Constants;
using InfraSphere.Domain.Entities;
using InfraSphere.Domain.Enums;

namespace InfraSphere.UnitTests.Fakes;

/// <summary>In-memory work orders and plans, over the shared asset and identity stores.</summary>
public sealed class FakeMaintenanceStore
{
    public FakeMaintenanceStore(FakeAssetStore assets) => Assets = assets;

    public FakeAssetStore Assets { get; }

    public List<WorkOrder> WorkOrders { get; } = new();

    public List<WorkOrderLog> Logs { get; } = new();

    public List<WorkOrderApproval> Approvals { get; } = new();

    public List<MaintenancePlan> Plans { get; } = new();

    public Dictionary<Guid, uint> ExpectedVersions { get; } = new();

    /// <summary>Vendor user → vendor, and the vendors that may take work.</summary>
    public Dictionary<Guid, Guid> VendorContacts { get; } = new();

    public Dictionary<Guid, string> AssignableVendors { get; } = new();

    public Dictionary<Guid, ServiceLevelTarget> ServiceLevels { get; } = new();
}

public sealed class FakeWorkOrderRepository : IWorkOrderRepository
{
    private static readonly WorkOrderStatus[] Finished =
        { WorkOrderStatus.Completed, WorkOrderStatus.Verified, WorkOrderStatus.Closed, WorkOrderStatus.Cancelled };

    private readonly FakeMaintenanceStore _store;

    public FakeWorkOrderRepository(FakeMaintenanceStore store) => _store = store;

    public Task<WorkOrder?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.WorkOrders.FirstOrDefault(w => w.Id == id));

    public Task<WorkOrderDetailResponse?> GetDetailAsync(Guid id, DateTime utcNow, CancellationToken cancellationToken = default)
    {
        var w = _store.WorkOrders.FirstOrDefault(x => x.Id == id);
        if (w is null)
        {
            return Task.FromResult<WorkOrderDetailResponse?>(null);
        }

        var logs = _store.Logs.Where(l => l.WorkOrderId == id).Concat(w.Logs).Distinct().ToList();

        return Task.FromResult<WorkOrderDetailResponse?>(new WorkOrderDetailResponse
        {
            Id = w.Id,
            Reference = w.Reference,
            Title = w.Title,
            Description = w.Description,
            Type = w.Type,
            Priority = w.Priority,
            Status = w.Status,
            SiteId = w.SiteId,
            AssetId = w.AssetId,
            LocationId = w.LocationId,
            AssignedToUserId = w.AssignedToUserId,
            AssignedVendorId = w.AssignedVendorId,
            DueAtUtc = w.DueAtUtc,
            IsOverdue = w.DueAtUtc < utcNow && !Finished.Contains(w.Status),
            EstimatedCost = w.EstimatedCost,
            CurrencyCode = w.CurrencyCode,
            ActualCost = logs.Sum(l => l.Cost ?? 0m),
            LabourMinutes = logs.Sum(l => l.LabourMinutes ?? 0),
            MaintenancePlanId = w.MaintenancePlanId,
            PlannedFor = w.PlannedFor,
            CompletedByUserId = w.CompletedByUserId,
            CompletionNotes = w.CompletionNotes,
            CancellationReason = w.CancellationReason,
            Version = w.Version,
            Tasks = w.Tasks.OrderBy(t => t.Sequence).Select(t => new WorkOrderTaskResponse
            {
                Id = t.Id,
                Sequence = t.Sequence,
                Description = t.Description,
                IsDone = t.IsDone
            }).ToList(),
            Logs = logs.OrderByDescending(l => l.CreatedAtUtc).ThenByDescending(l => l.Id).Select(l => new WorkOrderLogResponse
            {
                Id = l.Id,
                Type = l.Type,
                CreatedAtUtc = l.CreatedAtUtc,
                Notes = l.Notes,
                Cost = l.Cost,
                LabourMinutes = l.LabourMinutes,
                FromStatus = l.FromStatus,
                ToStatus = l.ToStatus
            }).ToList(),
            Approvals = _store.Approvals.Where(a => a.WorkOrderId == id).Select(a => new WorkOrderApprovalResponse
            {
                Id = a.Id,
                Decision = a.Decision,
                Amount = a.Amount
            }).ToList()
        });
    }

    public Task<PagedResult<WorkOrderSummaryResponse>> SearchAsync(WorkOrderSearchCriteria criteria, CancellationToken cancellationToken = default)
    {
        var query = criteria.Query;
        IEnumerable<WorkOrder> source = criteria.VendorId is { } vendorId
            ? _store.WorkOrders.Where(w => w.AssignedVendorId == vendorId)
            : _store.WorkOrders.Where(w => criteria.Scope.Includes(w.SiteId));

        if (query.SiteId is { } siteId) source = source.Where(w => w.SiteId == siteId);
        if (criteria.AssignedToUserId is { } assignee) source = source.Where(w => w.AssignedToUserId == assignee);
        if (query.Status is { } status) source = source.Where(w => w.Status == status);
        else if (!query.IncludeClosed) source = source.Where(w => !w.IsTerminal);
        if (query.OverdueOnly) source = source.Where(w => w.DueAtUtc < criteria.UtcNow && !Finished.Contains(w.Status));

        var all = source.OrderByDescending(w => w.Number).ToList();
        var items = all.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .Select(w => new WorkOrderSummaryResponse
            {
                Id = w.Id,
                Reference = w.Reference,
                Title = w.Title,
                Status = w.Status,
                SiteId = w.SiteId,
                AssignedToUserId = w.AssignedToUserId,
                AssignedVendorId = w.AssignedVendorId
            })
            .ToList();

        return Task.FromResult(new PagedResult<WorkOrderSummaryResponse>(items, all.Count, query.Page, query.PageSize));
    }

    public Task<bool> ExistsForPlanAsync(Guid planId, Guid assetId, DateOnly plannedFor, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.WorkOrders.Any(w => w.MaintenancePlanId == planId && w.AssetId == assetId && w.PlannedFor == plannedFor));

    public void SetExpectedVersion(WorkOrder workOrder, uint version) => _store.ExpectedVersions[workOrder.Id] = version;

    public void Add(WorkOrder workOrder)
    {
        // The database assigns the number from an identity column.
        workOrder.Number = _store.WorkOrders.Count + 1;
        _store.WorkOrders.Add(workOrder);
    }

    public void AddLog(WorkOrderLog log)
    {
        log.Id = _store.Logs.Count + 1;
        _store.Logs.Add(log);
    }

    public void AddApproval(WorkOrderApproval approval) => _store.Approvals.Add(approval);
}

public sealed class FakeMaintenancePlanRepository : IMaintenancePlanRepository
{
    private readonly FakeMaintenanceStore _store;

    public FakeMaintenancePlanRepository(FakeMaintenanceStore store) => _store = store;

    public Task<MaintenancePlan?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Plans.FirstOrDefault(p => p.Id == id));

    public Task<MaintenancePlanResponse?> GetResponseAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Plans.Where(p => p.Id == id).Select(Project).FirstOrDefault());

    public Task<IReadOnlyList<MaintenancePlanResponse>> ListAsync(SiteScope scope, Guid? siteId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<MaintenancePlanResponse>>(_store.Plans
            .Where(p => scope.Includes(p.SiteId) && (siteId == null || p.SiteId == siteId))
            .Select(Project)
            .ToList());

    public Task<IReadOnlyList<MaintenancePlan>> ListDueAsync(DateOnly latestDate, SiteScope scope, CancellationToken cancellationToken = default)
    {
        foreach (var plan in _store.Plans)
        {
            plan.Site ??= _store.Assets.Store.Sites.First(s => s.Id == plan.SiteId);
        }

        return Task.FromResult<IReadOnlyList<MaintenancePlan>>(_store.Plans
            .Where(p => p.IsActive && p.NextDueOn <= latestDate && scope.Includes(p.SiteId))
            .OrderBy(p => p.NextDueOn)
            .ToList());
    }

    public void Add(MaintenancePlan plan) => _store.Plans.Add(plan);

    public void ReplaceTasks(MaintenancePlan plan, IReadOnlyList<string> tasks)
    {
        plan.Tasks.Clear();
        var sequence = 1;
        foreach (var description in tasks)
        {
            plan.Tasks.Add(new MaintenanceTask { Id = Guid.NewGuid(), MaintenancePlanId = plan.Id, Sequence = sequence++, Description = description });
        }
    }

    private static MaintenancePlanResponse Project(MaintenancePlan p) => new()
    {
        Id = p.Id,
        Name = p.Name,
        SiteId = p.SiteId,
        AssetId = p.AssetId,
        CategoryId = p.CategoryId,
        IntervalUnit = p.IntervalUnit,
        IntervalValue = p.IntervalValue,
        NextDueOn = p.NextDueOn,
        LeadDays = p.LeadDays,
        IsActive = p.IsActive,
        Tasks = p.Tasks.OrderBy(t => t.Sequence).Select(t => t.Description).ToList()
    };
}

/// <summary>Works out eligibility from the users' real roles in the shared store.</summary>
public sealed class FakeAssigneeDirectory : IAssigneeDirectory
{
    private readonly FakeStore _store;

    public FakeAssigneeDirectory(FakeStore store) => _store = store;

    public Task<IReadOnlyList<AssigneeResponse>> ListForSiteAsync(Guid siteId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<AssigneeResponse>>(_store.Users
            .Where(u => Eligible(u, siteId))
            .Select(u => new AssigneeResponse { Id = u.Id, FullName = u.FullName, Email = u.Email })
            .ToList());

    public Task<bool> CanBeAssignedAsync(Guid userId, Guid siteId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Users.Any(u => u.Id == userId && Eligible(u, siteId)));

    private static bool Eligible(User user, Guid siteId)
    {
        var permissions = user.UserRoles.SelectMany(ur => ur.Role.RolePermissions).Select(rp => rp.Permission.Name).ToHashSet();
        return user.Status == UserStatus.Active &&
               permissions.Contains(Permissions.Maintenance.Complete) &&
               (user.PrimarySiteId == siteId || user.UserSites.Any(us => us.SiteId == siteId) || permissions.Contains(Permissions.Platform.GlobalScope));
    }
}

public sealed class FakeVendorAccess : IVendorAccess
{
    private readonly FakeMaintenanceStore _store;
    private readonly FakeCurrentUser _currentUser;

    public FakeVendorAccess(FakeMaintenanceStore store, FakeCurrentUser currentUser)
    {
        _store = store;
        _currentUser = currentUser;
    }

    public Task<Guid?> GetCallerVendorIdAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(_currentUser.UserId is { } id && _store.VendorContacts.TryGetValue(id, out var vendorId) ? vendorId : (Guid?)null);

    public Task<Result<string>> CheckAssignableAsync(Guid vendorId, DateTime utcNow, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.AssignableVendors.TryGetValue(vendorId, out var name)
            ? Result<string>.Success(name)
            : Result<string>.Invalid("vendor.not_assignable", "That vendor cannot take work."));

    public Task<ServiceLevelTarget?> FindServiceLevelAsync(Guid vendorId, Guid siteId, WorkOrderPriority priority, DateTime utcNow, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.ServiceLevels.TryGetValue(vendorId, out var target) ? target : null);
}
