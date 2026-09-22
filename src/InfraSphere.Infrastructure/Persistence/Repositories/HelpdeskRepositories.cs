using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Helpdesk;
using InfraSphere.Application.DTOs.Maintenance;
using InfraSphere.Domain.Constants;
using InfraSphere.Domain.Entities;
using InfraSphere.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace InfraSphere.Infrastructure.Persistence.Repositories;

public sealed class ServiceRequestRepository : IServiceRequestRepository
{
    private static readonly ServiceRequestStatus[] Finished =
    {
        ServiceRequestStatus.Resolved,
        ServiceRequestStatus.Closed,
        ServiceRequestStatus.Cancelled
    };

    private readonly InfraSphereDbContext _db;

    public ServiceRequestRepository(InfraSphereDbContext db) => _db = db;

    public Task<ServiceRequest?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        _db.ServiceRequests.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<ServiceRequestDetailResponse?> GetDetailAsync(Guid id, DateTime utcNow, CancellationToken cancellationToken = default)
    {
        // The entity carries the SLA arithmetic, so it is loaded and mapped rather than
        // projected: the rules live in one place, and this is one row.
        var r = await _db.ServiceRequests.AsNoTracking()
            .Include(x => x.Site)
            .Include(x => x.Location)
            .Include(x => x.Asset)
            .Include(x => x.Category)
            .Include(x => x.RequesterUser)
            .Include(x => x.AssignedToUser)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

        if (r is null)
        {
            return null;
        }

        var comments = await _db.RequestComments.AsNoTracking()
            .Where(c => c.ServiceRequestId == id)
            .OrderBy(c => c.CreatedAtUtc)
            .Select(c => new RequestCommentResponse
            {
                Id = c.Id,
                AuthorName = c.AuthorUser != null ? c.AuthorUser.FirstName + " " + c.AuthorUser.LastName : null,
                ActorEmail = c.ActorEmail,
                Body = c.Body,
                IsInternal = c.IsInternal,
                FromRequester = c.AuthorUserId != null && c.AuthorUserId == r.RequesterUserId,
                CreatedAtUtc = c.CreatedAtUtc
            })
            .ToListAsync(cancellationToken);

        var workOrder = r.WorkOrderId is { } woId
            ? await _db.WorkOrders.AsNoTracking().Where(w => w.Id == woId).Select(w => new { w.Number, w.Status }).FirstOrDefaultAsync(cancellationToken)
            : null;

        return new ServiceRequestDetailResponse
        {
            Id = r.Id,
            Reference = r.Reference,
            Title = r.Title,
            Description = r.Description,
            Status = r.Status,
            Priority = r.Priority,
            CategoryId = r.CategoryId,
            CategoryName = r.Category.Name,
            SiteId = r.SiteId,
            SiteCode = r.Site.Code,
            SiteName = r.Site.Name,
            LocationId = r.LocationId,
            LocationPath = r.Location?.Path,
            AssetId = r.AssetId,
            AssetTag = r.Asset?.AssetTag,
            AssetName = r.Asset?.Name,
            RequesterUserId = r.RequesterUserId,
            RequesterName = r.RequesterUser?.FullName,
            RequesterEmail = r.RequesterEmail,
            AssignedToUserId = r.AssignedToUserId,
            AssignedToName = r.AssignedToUser?.FullName,
            ResponseTargetMinutes = r.ResponseTargetMinutes,
            ResolutionTargetMinutes = r.ResolutionTargetMinutes,
            ResponseDueAtUtc = r.ResponseDueAtUtc,
            ResolutionDueAtUtc = r.CurrentResolutionDueAtUtc(utcNow),
            FirstRespondedAtUtc = r.FirstRespondedAtUtc,
            ResolvedAtUtc = r.ResolvedAtUtc,
            ResolutionNotes = r.ResolutionNotes,
            ClosedAtUtc = r.ClosedAtUtc,
            CancelledAtUtc = r.CancelledAtUtc,
            PausedMinutes = r.PausedMinutes,
            IsPaused = r.IsPaused,
            ElapsedActiveMinutes = r.ElapsedActiveMinutes(utcNow),
            IsResponseBreached = r.IsResponseBreached(utcNow),
            IsResolutionBreached = r.IsResolutionBreached(utcNow),
            WorkOrderId = r.WorkOrderId,
            WorkOrderReference = workOrder is null ? null : WorkOrder.FormatNumber(workOrder.Number),
            WorkOrderStatus = workOrder?.Status,
            SatisfactionRating = r.SatisfactionRating,
            SatisfactionComment = r.SatisfactionComment,
            CreatedAtUtc = r.CreatedAtUtc,
            Version = r.Version,
            Comments = comments
        };
    }

    public async Task<PagedResult<ServiceRequestSummaryResponse>> SearchAsync(ServiceRequestSearchCriteria criteria, CancellationToken cancellationToken = default)
    {
        var query = criteria.Query;
        var page = query.Page < 1 ? 1 : query.Page;
        var pageSize = query.PageSize is < 1 or > 200 ? 25 : query.PageSize;
        var now = criteria.UtcNow;

        IQueryable<ServiceRequest> source = _db.ServiceRequests.AsNoTracking();

        if (criteria.RequesterUserId is { } requester)
        {
            source = source.Where(r => r.RequesterUserId == requester);
        }
        else if (!criteria.Scope.IsGlobal)
        {
            var siteIds = criteria.Scope.SiteIds.ToList();
            source = source.Where(r => siteIds.Contains(r.SiteId));
        }

        if (query.SiteId is { } siteId) source = source.Where(r => r.SiteId == siteId);
        if (query.Priority is { } priority) source = source.Where(r => r.Priority == priority);
        if (query.CategoryId is { } categoryId) source = source.Where(r => r.CategoryId == categoryId);
        if (criteria.AssignedToUserId is { } assignee) source = source.Where(r => r.AssignedToUserId == assignee);
        if (query.Unassigned) source = source.Where(r => r.AssignedToUserId == null);

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var text = query.Search.Trim();
            var term = $"%{text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
            var digits = text.StartsWith("SR-", StringComparison.OrdinalIgnoreCase) ? text[3..] : text;
            long? number = long.TryParse(digits, out var n) ? n : null;
            source = source.Where(r => EF.Functions.ILike(r.Title, term, "\\") || (number != null && r.Number == number));
        }

        if (query.Status is { } status)
        {
            source = source.Where(r => r.Status == status);
        }
        else if (!query.IncludeClosed)
        {
            source = source.Where(r => r.Status != ServiceRequestStatus.Closed && r.Status != ServiceRequestStatus.Cancelled);
        }

        if (query.BreachedOnly)
        {
            // A paused ticket breached if its deadline had already passed when the pause began.
            source = source.Where(r =>
                !Finished.Contains(r.Status) &&
                r.ResolutionDueAtUtc != null &&
                r.ResolutionDueAtUtc < (r.PausedSinceUtc ?? now));
        }

        var totalCount = await source.CountAsync(cancellationToken);
        if (totalCount == 0)
        {
            return PagedResult<ServiceRequestSummaryResponse>.Empty(page, pageSize);
        }

        var descending = query.SortBy is null || query.SortDescending;
        IOrderedQueryable<ServiceRequest> ordered = (query.SortBy?.ToLowerInvariant()) switch
        {
            "createdat" => descending ? source.OrderByDescending(r => r.CreatedAtUtc) : source.OrderBy(r => r.CreatedAtUtc),
            "priority" => descending ? source.OrderByDescending(r => r.Priority) : source.OrderBy(r => r.Priority),
            "status" => descending ? source.OrderByDescending(r => r.Status) : source.OrderBy(r => r.Status),
            "resolutiondue" => descending ? source.OrderByDescending(r => r.ResolutionDueAtUtc) : source.OrderBy(r => r.ResolutionDueAtUtc),
            _ => descending ? source.OrderByDescending(r => r.Number) : source.OrderBy(r => r.Number)
        };

        var rows = await ordered.ThenByDescending(r => r.Number)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Include(r => r.Site)
            .Include(r => r.Location)
            .Include(r => r.Category)
            .Include(r => r.RequesterUser)
            .Include(r => r.AssignedToUser)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);

        var items = rows.Select(r => new ServiceRequestSummaryResponse
        {
            Id = r.Id,
            Reference = r.Reference,
            Title = r.Title,
            Status = r.Status,
            Priority = r.Priority,
            CategoryName = r.Category.Name,
            SiteId = r.SiteId,
            SiteCode = r.Site.Code,
            LocationName = r.Location?.Name,
            RequesterName = r.RequesterUser?.FullName ?? r.RequesterEmail,
            AssignedToUserId = r.AssignedToUserId,
            AssignedToName = r.AssignedToUser?.FullName,
            CreatedAtUtc = r.CreatedAtUtc,
            ResolutionDueAtUtc = r.CurrentResolutionDueAtUtc(now),
            IsPaused = r.IsPaused,
            IsResponseBreached = r.IsResponseBreached(now),
            IsResolutionBreached = r.IsResolutionBreached(now)
        }).ToList();

        return new PagedResult<ServiceRequestSummaryResponse>(items, totalCount, page, pageSize);
    }

    public async Task<IReadOnlyList<ServiceRequest>> ListResolvedBeforeAsync(DateTime resolvedBeforeUtc, int limit, CancellationToken cancellationToken = default) =>
        await _db.ServiceRequests
            .Where(r => r.Status == ServiceRequestStatus.Resolved && r.ResolvedAtUtc < resolvedBeforeUtc)
            .OrderBy(r => r.ResolvedAtUtc)
            .Take(limit)
            .ToListAsync(cancellationToken);

    public void Add(ServiceRequest request) => _db.ServiceRequests.Add(request);

    public void AddComment(RequestComment comment) => _db.RequestComments.Add(comment);
}

public sealed class HelpdeskConfigurationRepository : IHelpdeskConfigurationRepository
{
    private readonly InfraSphereDbContext _db;

    public HelpdeskConfigurationRepository(InfraSphereDbContext db) => _db = db;

    public Task<RequestCategory?> FindCategoryAsync(Guid id, CancellationToken cancellationToken = default) =>
        _db.RequestCategories.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public async Task<IReadOnlyList<RequestCategory>> ListCategoriesAsync(bool includeInactive, CancellationToken cancellationToken = default) =>
        await _db.RequestCategories.AsNoTracking()
            .Where(c => includeInactive || c.IsActive)
            .OrderBy(c => c.Name)
            .ToListAsync(cancellationToken);

    public Task<bool> CategoryCodeExistsAsync(string code, Guid? excludingId, CancellationToken cancellationToken = default) =>
        _db.RequestCategories.AnyAsync(c => c.Code == code && (excludingId == null || c.Id != excludingId.Value), cancellationToken);

    public void AddCategory(RequestCategory category) => _db.RequestCategories.Add(category);

    public async Task<SlaPolicy?> FindPolicyAsync(Guid categoryId, WorkOrderPriority priority, CancellationToken cancellationToken = default) =>
        await _db.SlaPolicies.AsNoTracking()
            .Where(p => p.Priority == priority && (p.CategoryId == categoryId || p.CategoryId == null))
            // The category's own policy wins over the estate-wide default.
            .OrderBy(p => p.CategoryId == null ? 1 : 0)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<SlaPolicy?> FindPolicyByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        _db.SlaPolicies.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public async Task<IReadOnlyList<SlaPolicyResponse>> ListPoliciesAsync(CancellationToken cancellationToken = default) =>
        await _db.SlaPolicies.AsNoTracking()
            .OrderBy(p => p.Category != null ? p.Category.Name : "").ThenBy(p => p.Priority)
            .Select(p => new SlaPolicyResponse
            {
                Id = p.Id,
                CategoryId = p.CategoryId,
                CategoryName = p.Category != null ? p.Category.Name : null,
                Priority = p.Priority,
                ResponseMinutes = p.ResponseMinutes,
                ResolutionMinutes = p.ResolutionMinutes
            })
            .ToListAsync(cancellationToken);

    public Task<bool> PolicyExistsAsync(Guid? categoryId, WorkOrderPriority priority, Guid? excludingId, CancellationToken cancellationToken = default) =>
        _db.SlaPolicies.AnyAsync(p => p.CategoryId == categoryId && p.Priority == priority && (excludingId == null || p.Id != excludingId.Value), cancellationToken);

    public void AddPolicy(SlaPolicy policy) => _db.SlaPolicies.Add(policy);

    public void RemovePolicy(SlaPolicy policy) => _db.SlaPolicies.Remove(policy);
}

public sealed class HelpdeskAgentDirectory : IHelpdeskAgentDirectory
{
    private static readonly ServiceRequestStatus[] OpenStatuses =
    {
        ServiceRequestStatus.Assigned,
        ServiceRequestStatus.InProgress,
        ServiceRequestStatus.AwaitingRequester,
        ServiceRequestStatus.AwaitingParts
    };

    private readonly InfraSphereDbContext _db;

    public HelpdeskAgentDirectory(InfraSphereDbContext db) => _db = db;

    public async Task<IReadOnlyList<AssigneeResponse>> ListForSiteAsync(Guid siteId, CancellationToken cancellationToken = default) =>
        await Eligible(siteId)
            .OrderBy(u => u.FirstName).ThenBy(u => u.LastName)
            .Select(u => new AssigneeResponse
            {
                Id = u.Id,
                FullName = u.FirstName + " " + u.LastName,
                Email = u.Email,
                JobTitle = u.JobTitle,
                OpenWorkOrders = _db.ServiceRequests.Count(r => r.AssignedToUserId == u.Id && OpenStatuses.Contains(r.Status))
            })
            .ToListAsync(cancellationToken);

    public Task<bool> CanBeAssignedAsync(Guid userId, Guid siteId, CancellationToken cancellationToken = default) =>
        Eligible(siteId).AnyAsync(u => u.Id == userId, cancellationToken);

    private IQueryable<User> Eligible(Guid siteId) =>
        _db.Users.AsNoTracking().Where(u =>
            u.Status == UserStatus.Active &&
            u.UserRoles.Any(ur => ur.Role.RolePermissions.Any(rp => rp.Permission.Name == Permissions.Helpdesk.Resolve)) &&
            (u.PrimarySiteId == siteId ||
             u.UserSites.Any(us => us.SiteId == siteId) ||
             u.UserRoles.Any(ur => ur.Role.RolePermissions.Any(rp => rp.Permission.Name == Permissions.Platform.GlobalScope))));
}
