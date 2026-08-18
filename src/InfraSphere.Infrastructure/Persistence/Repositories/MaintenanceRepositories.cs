using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Maintenance;
using InfraSphere.Domain.Constants;
using InfraSphere.Domain.Entities;
using InfraSphere.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace InfraSphere.Infrastructure.Persistence.Repositories;

public sealed class WorkOrderRepository : IWorkOrderRepository
{
    private static readonly WorkOrderStatus[] FinishedStatuses =
    {
        WorkOrderStatus.Completed,
        WorkOrderStatus.Verified,
        WorkOrderStatus.Closed,
        WorkOrderStatus.Cancelled
    };

    private readonly InfraSphereDbContext _db;

    public WorkOrderRepository(InfraSphereDbContext db) => _db = db;

    public Task<WorkOrder?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        _db.WorkOrders.Include(w => w.Tasks).FirstOrDefaultAsync(w => w.Id == id, cancellationToken);

    public async Task<WorkOrderDetailResponse?> GetDetailAsync(Guid id, DateTime utcNow, CancellationToken cancellationToken = default)
    {
        var detail = await _db.WorkOrders
            .AsNoTracking()
            .Where(w => w.Id == id)
            .Select(w => new WorkOrderDetailResponse
            {
                Id = w.Id,
                Reference = "WO-" + w.Number.ToString("000000"),
                Title = w.Title,
                Description = w.Description,
                Type = w.Type,
                Priority = w.Priority,
                Status = w.Status,
                SiteId = w.SiteId,
                SiteCode = w.Site.Code,
                SiteName = w.Site.Name,
                AssetId = w.AssetId,
                AssetTag = w.Asset != null ? w.Asset.AssetTag : null,
                AssetName = w.Asset != null ? w.Asset.Name : null,
                LocationId = w.LocationId,
                LocationPath = w.Location != null ? w.Location.Path : null,
                RequestedByUserId = w.RequestedByUserId,
                RequestedByName = w.RequestedByUser != null ? w.RequestedByUser.FirstName + " " + w.RequestedByUser.LastName : null,
                AssignedToUserId = w.AssignedToUserId,
                AssignedToName = w.AssignedToUser != null ? w.AssignedToUser.FirstName + " " + w.AssignedToUser.LastName : null,
                AssignedVendorId = w.AssignedVendorId,
                DueAtUtc = w.DueAtUtc,
                IsOverdue = w.DueAtUtc != null && w.DueAtUtc < utcNow && !FinishedStatuses.Contains(w.Status),
                EstimatedCost = w.EstimatedCost,
                CurrencyCode = w.CurrencyCode,
                ActualCost = w.Logs.Sum(l => l.Cost ?? 0m),
                LabourMinutes = w.Logs.Sum(l => l.LabourMinutes ?? 0),
                MaintenancePlanId = w.MaintenancePlanId,
                MaintenancePlanName = w.MaintenancePlan != null ? w.MaintenancePlan.Name : null,
                PlannedFor = w.PlannedFor,
                ServiceRequestId = w.ServiceRequestId,
                ApprovedAtUtc = w.ApprovedAtUtc,
                AssignedAtUtc = w.AssignedAtUtc,
                StartedAtUtc = w.StartedAtUtc,
                CompletedAtUtc = w.CompletedAtUtc,
                CompletedByUserId = w.CompletedByUserId,
                CompletionNotes = w.CompletionNotes,
                VerifiedAtUtc = w.VerifiedAtUtc,
                ClosedAtUtc = w.ClosedAtUtc,
                CancelledAtUtc = w.CancelledAtUtc,
                CancellationReason = w.CancellationReason,
                CreatedAtUtc = w.CreatedAtUtc,
                UpdatedAtUtc = w.UpdatedAtUtc,
                Version = w.Version,
                Tasks = w.Tasks.OrderBy(t => t.Sequence).Select(t => new WorkOrderTaskResponse
                {
                    Id = t.Id,
                    Sequence = t.Sequence,
                    Description = t.Description,
                    IsDone = t.IsDone,
                    DoneAtUtc = t.DoneAtUtc
                }).ToList(),
                Logs = w.Logs.OrderByDescending(l => l.CreatedAtUtc).ThenByDescending(l => l.Id).Select(l => new WorkOrderLogResponse
                {
                    Id = l.Id,
                    Type = l.Type,
                    CreatedAtUtc = l.CreatedAtUtc,
                    ActorEmail = l.ActorEmail,
                    Notes = l.Notes,
                    LabourMinutes = l.LabourMinutes,
                    PartDescription = l.PartDescription,
                    Quantity = l.Quantity,
                    UnitCost = l.UnitCost,
                    Cost = l.Cost,
                    FromStatus = l.FromStatus,
                    ToStatus = l.ToStatus
                }).ToList(),
                Approvals = w.Approvals.OrderByDescending(a => a.DecidedAtUtc).Select(a => new WorkOrderApprovalResponse
                {
                    Id = a.Id,
                    Decision = a.Decision,
                    Amount = a.Amount,
                    Notes = a.Notes,
                    ActorEmail = a.ActorEmail,
                    DecidedAtUtc = a.DecidedAtUtc
                }).ToList()
            })
            .AsSplitQuery()
            .FirstOrDefaultAsync(cancellationToken);

        if (detail?.AssignedVendorId is { } vendorId)
        {
            detail = detail with { AssignedVendorName = await VendorNameAsync(vendorId, cancellationToken) };
        }

        return detail;
    }

    public async Task<PagedResult<WorkOrderSummaryResponse>> SearchAsync(WorkOrderSearchCriteria criteria, CancellationToken cancellationToken = default)
    {
        var query = criteria.Query;
        var page = query.Page < 1 ? 1 : query.Page;
        var pageSize = query.PageSize is < 1 or > 200 ? 25 : query.PageSize;
        var now = criteria.UtcNow;

        IQueryable<WorkOrder> source = _db.WorkOrders.AsNoTracking();

        if (criteria.VendorId is { } vendorId)
        {
            source = source.Where(w => w.AssignedVendorId == vendorId);
        }
        else if (!criteria.Scope.IsGlobal)
        {
            var siteIds = criteria.Scope.SiteIds.ToList();
            source = source.Where(w => siteIds.Contains(w.SiteId));
        }

        if (query.SiteId is { } siteId) source = source.Where(w => w.SiteId == siteId);
        if (query.AssetId is { } assetId) source = source.Where(w => w.AssetId == assetId);
        if (query.Priority is { } priority) source = source.Where(w => w.Priority == priority);
        if (query.Type is { } type) source = source.Where(w => w.Type == type);
        if (criteria.AssignedToUserId is { } assignee) source = source.Where(w => w.AssignedToUserId == assignee);

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var text = query.Search.Trim();
            var term = $"%{text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
            var number = ParseNumber(text);
            source = source.Where(w =>
                EF.Functions.ILike(w.Title, term, "\\") ||
                (w.Description != null && EF.Functions.ILike(w.Description, term, "\\")) ||
                (number != null && w.Number == number));
        }

        if (query.Status is { } status)
        {
            source = source.Where(w => w.Status == status);
        }
        else if (!query.IncludeClosed)
        {
            source = source.Where(w => w.Status != WorkOrderStatus.Closed && w.Status != WorkOrderStatus.Cancelled);
        }

        if (query.OverdueOnly)
        {
            source = source.Where(w => w.DueAtUtc != null && w.DueAtUtc < now && !FinishedStatuses.Contains(w.Status));
        }

        var totalCount = await source.CountAsync(cancellationToken);
        if (totalCount == 0)
        {
            return PagedResult<WorkOrderSummaryResponse>.Empty(page, pageSize);
        }

        var descending = query.SortBy is null || query.SortDescending;
        IOrderedQueryable<WorkOrder> ordered = (query.SortBy?.ToLowerInvariant()) switch
        {
            "dueat" => descending ? source.OrderByDescending(w => w.DueAtUtc) : source.OrderBy(w => w.DueAtUtc),
            "priority" => descending ? source.OrderByDescending(w => w.Priority) : source.OrderBy(w => w.Priority),
            "status" => descending ? source.OrderByDescending(w => w.Status) : source.OrderBy(w => w.Status),
            "createdat" => descending ? source.OrderByDescending(w => w.CreatedAtUtc) : source.OrderBy(w => w.CreatedAtUtc),
            _ => descending ? source.OrderByDescending(w => w.Number) : source.OrderBy(w => w.Number)
        };

        var items = await ordered.ThenByDescending(w => w.Number)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(w => new WorkOrderSummaryResponse
            {
                Id = w.Id,
                Reference = "WO-" + w.Number.ToString("000000"),
                Title = w.Title,
                Type = w.Type,
                Priority = w.Priority,
                Status = w.Status,
                SiteId = w.SiteId,
                SiteCode = w.Site.Code,
                AssetId = w.AssetId,
                AssetTag = w.Asset != null ? w.Asset.AssetTag : null,
                AssetName = w.Asset != null ? w.Asset.Name : null,
                LocationName = w.Location != null ? w.Location.Name : null,
                AssignedToUserId = w.AssignedToUserId,
                AssignedToName = w.AssignedToUser != null ? w.AssignedToUser.FirstName + " " + w.AssignedToUser.LastName : null,
                AssignedVendorId = w.AssignedVendorId,
                DueAtUtc = w.DueAtUtc,
                IsOverdue = w.DueAtUtc != null && w.DueAtUtc < now && !FinishedStatuses.Contains(w.Status),
                CreatedAtUtc = w.CreatedAtUtc
            })
            .ToListAsync(cancellationToken);

        var vendorIds = items.Select(i => i.AssignedVendorId).OfType<Guid>().Distinct().ToList();
        if (vendorIds.Count > 0)
        {
            var names = await VendorNamesAsync(vendorIds, cancellationToken);
            items = items.Select(i => i.AssignedVendorId is { } v && names.TryGetValue(v, out var n) ? i with { AssignedVendorName = n } : i).ToList();
        }

        return new PagedResult<WorkOrderSummaryResponse>(items, totalCount, page, pageSize);
    }

    public Task<bool> ExistsForPlanAsync(Guid planId, Guid assetId, DateOnly plannedFor, CancellationToken cancellationToken = default) =>
        _db.WorkOrders.AnyAsync(w => w.MaintenancePlanId == planId && w.AssetId == assetId && w.PlannedFor == plannedFor, cancellationToken);

    public void SetExpectedVersion(WorkOrder workOrder, uint version) =>
        _db.Entry(workOrder).Property(w => w.Version).OriginalValue = version;

    public void Add(WorkOrder workOrder) => _db.WorkOrders.Add(workOrder);

    public void AddLog(WorkOrderLog log) => _db.WorkOrderLogs.Add(log);

    public void AddApproval(WorkOrderApproval approval) => _db.WorkOrderApprovals.Add(approval);

    /// <summary>"WO-000123", "000123" or "123" all find work order 123.</summary>
    private static long? ParseNumber(string text)
    {
        var digits = text.StartsWith("WO-", StringComparison.OrdinalIgnoreCase) ? text[3..] : text;
        return long.TryParse(digits, out var number) ? number : null;
    }

    private async Task<string?> VendorNameAsync(Guid vendorId, CancellationToken cancellationToken) =>
        (await VendorNamesAsync(new[] { vendorId }, cancellationToken)).GetValueOrDefault(vendorId);

    /// <summary>Overridden once the vendor register exists; until then there are no names to find.</summary>
    private Task<Dictionary<Guid, string>> VendorNamesAsync(IReadOnlyCollection<Guid> vendorIds, CancellationToken cancellationToken) =>
        Task.FromResult(new Dictionary<Guid, string>());
}

public sealed class MaintenancePlanRepository : IMaintenancePlanRepository
{
    private readonly InfraSphereDbContext _db;

    public MaintenancePlanRepository(InfraSphereDbContext db) => _db = db;

    public Task<MaintenancePlan?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        _db.MaintenancePlans.Include(p => p.Tasks).Include(p => p.Site).FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public Task<MaintenancePlanResponse?> GetResponseAsync(Guid id, CancellationToken cancellationToken = default) =>
        Project(_db.MaintenancePlans.AsNoTracking().Where(p => p.Id == id)).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<MaintenancePlanResponse>> ListAsync(SiteScope scope, Guid? siteId, CancellationToken cancellationToken = default)
    {
        IQueryable<MaintenancePlan> source = _db.MaintenancePlans.AsNoTracking();

        if (!scope.IsGlobal)
        {
            var siteIds = scope.SiteIds.ToList();
            source = source.Where(p => siteIds.Contains(p.SiteId));
        }

        if (siteId is { } id)
        {
            source = source.Where(p => p.SiteId == id);
        }

        return await Project(source.OrderBy(p => p.NextDueOn).ThenBy(p => p.Name)).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<MaintenancePlan>> ListDueAsync(DateOnly latestDate, SiteScope scope, CancellationToken cancellationToken = default)
    {
        IQueryable<MaintenancePlan> source = _db.MaintenancePlans
            .Include(p => p.Tasks)
            .Include(p => p.Site)
            .Where(p => p.IsActive && p.NextDueOn <= latestDate);

        if (!scope.IsGlobal)
        {
            var siteIds = scope.SiteIds.ToList();
            source = source.Where(p => siteIds.Contains(p.SiteId));
        }

        return await source.OrderBy(p => p.NextDueOn).AsSplitQuery().ToListAsync(cancellationToken);
    }

    public void Add(MaintenancePlan plan) => _db.MaintenancePlans.Add(plan);

    public void ReplaceTasks(MaintenancePlan plan, IReadOnlyList<string> tasks)
    {
        foreach (var existing in plan.Tasks.ToList())
        {
            plan.Tasks.Remove(existing);
            _db.MaintenanceTasks.Remove(existing);
        }

        var sequence = 1;
        foreach (var description in tasks.Where(t => !string.IsNullOrWhiteSpace(t)))
        {
            var task = new MaintenanceTask
            {
                Id = Guid.NewGuid(),
                MaintenancePlanId = plan.Id,
                Sequence = sequence++,
                Description = description.Trim()
            };

            plan.Tasks.Add(task);
        }
    }

    private static IQueryable<MaintenancePlanResponse> Project(IQueryable<MaintenancePlan> source) =>
        source.Select(p => new MaintenancePlanResponse
        {
            Id = p.Id,
            Name = p.Name,
            Instructions = p.Instructions,
            SiteId = p.SiteId,
            SiteCode = p.Site.Code,
            AssetId = p.AssetId,
            AssetTag = p.Asset != null ? p.Asset.AssetTag : null,
            CategoryId = p.CategoryId,
            CategoryName = p.Category != null ? p.Category.Name : null,
            IntervalUnit = p.IntervalUnit,
            IntervalValue = p.IntervalValue,
            NextDueOn = p.NextDueOn,
            LeadDays = p.LeadDays,
            Priority = p.Priority,
            EstimatedMinutes = p.EstimatedMinutes,
            IsActive = p.IsActive,
            LastGeneratedAtUtc = p.LastGeneratedAtUtc,
            Tasks = p.Tasks.OrderBy(t => t.Sequence).Select(t => t.Description).ToList()
        });
}

public sealed class AssigneeDirectory : IAssigneeDirectory
{
    private static readonly WorkOrderStatus[] OpenStatuses =
    {
        WorkOrderStatus.Assigned,
        WorkOrderStatus.InProgress,
        WorkOrderStatus.OnHold
    };

    private readonly InfraSphereDbContext _db;

    public AssigneeDirectory(InfraSphereDbContext db) => _db = db;

    public async Task<IReadOnlyList<AssigneeResponse>> ListForSiteAsync(Guid siteId, CancellationToken cancellationToken = default) =>
        await Eligible(siteId)
            .OrderBy(u => u.FirstName).ThenBy(u => u.LastName)
            .Select(u => new AssigneeResponse
            {
                Id = u.Id,
                FullName = u.FirstName + " " + u.LastName,
                Email = u.Email,
                JobTitle = u.JobTitle,
                OpenWorkOrders = _db.WorkOrders.Count(w => w.AssignedToUserId == u.Id && OpenStatuses.Contains(w.Status))
            })
            .ToListAsync(cancellationToken);

    public Task<bool> CanBeAssignedAsync(Guid userId, Guid siteId, CancellationToken cancellationToken = default) =>
        Eligible(siteId).AnyAsync(u => u.Id == userId, cancellationToken);

    /// <summary>Active, able to complete maintenance work, and able to act at the site.</summary>
    private IQueryable<User> Eligible(Guid siteId) =>
        _db.Users.AsNoTracking().Where(u =>
            u.Status == UserStatus.Active &&
            u.UserRoles.Any(ur => ur.Role.RolePermissions.Any(rp => rp.Permission.Name == Permissions.Maintenance.Complete)) &&
            (u.PrimarySiteId == siteId ||
             u.UserSites.Any(us => us.SiteId == siteId) ||
             u.UserRoles.Any(ur => ur.Role.RolePermissions.Any(rp => rp.Permission.Name == Permissions.Platform.GlobalScope))));
}

/// <summary>
/// Stands in until the vendor register is built: nobody signs in as a vendor, and no
/// vendor can be given work.
/// </summary>
public sealed class NoVendorAccess : IVendorAccess
{
    public Task<Guid?> GetCallerVendorIdAsync(CancellationToken cancellationToken = default) => Task.FromResult<Guid?>(null);

    public Task<Result<string>> CheckAssignableAsync(Guid vendorId, DateTime utcNow, CancellationToken cancellationToken = default) =>
        Task.FromResult(Result<string>.NotFound("vendor.not_found", "That vendor does not exist."));
}
