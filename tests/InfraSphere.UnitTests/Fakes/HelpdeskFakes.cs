using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Helpdesk;
using InfraSphere.Application.DTOs.Maintenance;
using InfraSphere.Domain.Constants;
using InfraSphere.Domain.Entities;
using InfraSphere.Domain.Enums;

namespace InfraSphere.UnitTests.Fakes;

public sealed class FakeHelpdeskStore
{
    public List<ServiceRequest> Requests { get; } = new();

    public List<RequestComment> Comments { get; } = new();

    public List<RequestCategory> Categories { get; } = new();

    public List<SlaPolicy> Policies { get; } = new();
}

public sealed class FakeServiceRequestRepository : IServiceRequestRepository
{
    private readonly FakeHelpdeskStore _store;

    public FakeServiceRequestRepository(FakeHelpdeskStore store) => _store = store;

    public Task<ServiceRequest?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Requests.FirstOrDefault(r => r.Id == id));

    public Task<ServiceRequestDetailResponse?> GetDetailAsync(Guid id, DateTime utcNow, CancellationToken cancellationToken = default)
    {
        var r = _store.Requests.FirstOrDefault(x => x.Id == id);
        if (r is null)
        {
            return Task.FromResult<ServiceRequestDetailResponse?>(null);
        }

        return Task.FromResult<ServiceRequestDetailResponse?>(new ServiceRequestDetailResponse
        {
            Id = r.Id,
            Reference = r.Reference,
            Title = r.Title,
            Status = r.Status,
            Priority = r.Priority,
            CategoryId = r.CategoryId,
            SiteId = r.SiteId,
            RequesterUserId = r.RequesterUserId,
            AssignedToUserId = r.AssignedToUserId,
            ResponseTargetMinutes = r.ResponseTargetMinutes,
            ResolutionTargetMinutes = r.ResolutionTargetMinutes,
            ResponseDueAtUtc = r.ResponseDueAtUtc,
            ResolutionDueAtUtc = r.CurrentResolutionDueAtUtc(utcNow),
            FirstRespondedAtUtc = r.FirstRespondedAtUtc,
            ResolvedAtUtc = r.ResolvedAtUtc,
            ResolutionNotes = r.ResolutionNotes,
            PausedMinutes = r.PausedMinutes,
            IsPaused = r.IsPaused,
            ElapsedActiveMinutes = r.ElapsedActiveMinutes(utcNow),
            IsResponseBreached = r.IsResponseBreached(utcNow),
            IsResolutionBreached = r.IsResolutionBreached(utcNow),
            WorkOrderId = r.WorkOrderId,
            SatisfactionRating = r.SatisfactionRating,
            Comments = _store.Comments.Where(c => c.ServiceRequestId == id).Select(c => new RequestCommentResponse
            {
                Id = c.Id,
                Body = c.Body,
                IsInternal = c.IsInternal,
                FromRequester = c.AuthorUserId == r.RequesterUserId
            }).ToList()
        });
    }

    public Task<PagedResult<ServiceRequestSummaryResponse>> SearchAsync(ServiceRequestSearchCriteria criteria, CancellationToken cancellationToken = default)
    {
        IEnumerable<ServiceRequest> source = criteria.RequesterUserId is { } requester
            ? _store.Requests.Where(r => r.RequesterUserId == requester)
            : _store.Requests.Where(r => criteria.Scope.Includes(r.SiteId));

        if (criteria.Query.BreachedOnly)
        {
            source = source.Where(r => !r.IsFinished && r.ResolutionDueAtUtc < (r.PausedSinceUtc ?? criteria.UtcNow));
        }

        var all = source.OrderByDescending(r => r.Number).Select(r => new ServiceRequestSummaryResponse
        {
            Id = r.Id,
            Reference = r.Reference,
            Title = r.Title,
            Status = r.Status,
            SiteId = r.SiteId,
            IsResolutionBreached = r.IsResolutionBreached(criteria.UtcNow)
        }).ToList();

        return Task.FromResult(new PagedResult<ServiceRequestSummaryResponse>(all, all.Count, 1, Math.Max(all.Count, 1)));
    }

    public Task<IReadOnlyList<ServiceRequest>> ListResolvedBeforeAsync(DateTime resolvedBeforeUtc, int limit, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ServiceRequest>>(_store.Requests
            .Where(r => r.Status == ServiceRequestStatus.Resolved && r.ResolvedAtUtc < resolvedBeforeUtc)
            .Take(limit)
            .ToList());

    public void Add(ServiceRequest request)
    {
        request.Number = _store.Requests.Count + 1;
        _store.Requests.Add(request);
    }

    public void AddComment(RequestComment comment) => _store.Comments.Add(comment);
}

public sealed class FakeHelpdeskConfigurationRepository : IHelpdeskConfigurationRepository
{
    private readonly FakeHelpdeskStore _store;

    public FakeHelpdeskConfigurationRepository(FakeHelpdeskStore store) => _store = store;

    public Task<RequestCategory?> FindCategoryAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Categories.FirstOrDefault(c => c.Id == id));

    public Task<IReadOnlyList<RequestCategory>> ListCategoriesAsync(bool includeInactive, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<RequestCategory>>(_store.Categories.Where(c => includeInactive || c.IsActive).ToList());

    public Task<bool> CategoryCodeExistsAsync(string code, Guid? excludingId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Categories.Any(c => c.Code == code && c.Id != excludingId));

    public void AddCategory(RequestCategory category) => _store.Categories.Add(category);

    public Task<SlaPolicy?> FindPolicyAsync(Guid categoryId, WorkOrderPriority priority, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Policies
            .Where(p => p.Priority == priority && (p.CategoryId == categoryId || p.CategoryId == null))
            .OrderBy(p => p.CategoryId == null ? 1 : 0)
            .FirstOrDefault());

    public Task<SlaPolicy?> FindPolicyByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Policies.FirstOrDefault(p => p.Id == id));

    public Task<IReadOnlyList<SlaPolicyResponse>> ListPoliciesAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<SlaPolicyResponse>>(_store.Policies.Select(p => new SlaPolicyResponse
        {
            Id = p.Id,
            CategoryId = p.CategoryId,
            Priority = p.Priority,
            ResponseMinutes = p.ResponseMinutes,
            ResolutionMinutes = p.ResolutionMinutes
        }).ToList());

    public Task<bool> PolicyExistsAsync(Guid? categoryId, WorkOrderPriority priority, Guid? excludingId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Policies.Any(p => p.CategoryId == categoryId && p.Priority == priority && p.Id != excludingId));

    public void AddPolicy(SlaPolicy policy) => _store.Policies.Add(policy);

    public void RemovePolicy(SlaPolicy policy) => _store.Policies.Remove(policy);
}

public sealed class FakeHelpdeskAgentDirectory : IHelpdeskAgentDirectory
{
    private readonly FakeStore _store;

    public FakeHelpdeskAgentDirectory(FakeStore store) => _store = store;

    public Task<IReadOnlyList<AssigneeResponse>> ListForSiteAsync(Guid siteId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<AssigneeResponse>>(_store.Users.Where(u => Eligible(u, siteId))
            .Select(u => new AssigneeResponse { Id = u.Id, FullName = u.FullName, Email = u.Email }).ToList());

    public Task<bool> CanBeAssignedAsync(Guid userId, Guid siteId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Users.Any(u => u.Id == userId && Eligible(u, siteId)));

    private static bool Eligible(User user, Guid siteId)
    {
        var permissions = user.UserRoles.SelectMany(ur => ur.Role.RolePermissions).Select(rp => rp.Permission.Name).ToHashSet();
        return user.Status == UserStatus.Active &&
               permissions.Contains(Permissions.Helpdesk.Resolve) &&
               (user.PrimarySiteId == siteId || user.UserSites.Any(us => us.SiteId == siteId) || permissions.Contains(Permissions.Platform.GlobalScope));
    }
}
