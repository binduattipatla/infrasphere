using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Helpdesk;
using InfraSphere.Application.DTOs.Maintenance;
using InfraSphere.Domain.Constants;
using InfraSphere.Domain.Entities;
using InfraSphere.Domain.Enums;

namespace InfraSphere.Application.Services;

/// <summary>Helpdesk settings, bound from the <c>Helpdesk</c> configuration section.</summary>
public sealed class HelpdeskOptions
{
    public const string SectionName = "Helpdesk";

    /// <summary>A resolved ticket the requester has not reopened is closed after this long.</summary>
    public TimeSpan AutoCloseAfter { get; set; } = TimeSpan.FromDays(5);

    public bool SchedulerEnabled { get; set; } = true;

    public TimeSpan SchedulerInterval { get; set; } = TimeSpan.FromHours(1);
}

/// <summary>
/// Helpdesk tickets: raising them, working them, and handing them to maintenance.
/// </summary>
/// <remarks>
/// <para><b>Two audiences.</b> The helpdesk — anyone holding <c>helpdesk.assign</c> or
/// <c>helpdesk.resolve</c> — sees tickets at the sites in their scope. Everyone else sees
/// only the tickets they raised, at any site: a requester is defined by the permissions
/// they lack, which is exactly the role a self-registered user gets.</para>
/// <para><b>The requester's own moves.</b> Whoever raised a ticket may comment on it,
/// cancel it before work starts, close or reopen it once resolved, and rate it. A comment
/// from them while it is waiting on them restarts the clock.</para>
/// </remarks>
public sealed class ServiceRequestService : IServiceRequestService
{
    private static readonly ServiceRequestAction[] WorkActions =
    {
        ServiceRequestAction.Start,
        ServiceRequestAction.AwaitRequester,
        ServiceRequestAction.AwaitParts,
        ServiceRequestAction.Resume,
        ServiceRequestAction.Resolve
    };

    private readonly IServiceRequestRepository _requests;
    private readonly IHelpdeskConfigurationRepository _configuration;
    private readonly IHelpdeskAgentDirectory _agents;
    private readonly ISiteRepository _sites;
    private readonly ILocationRepository _locations;
    private readonly IAssetRepository _assets;
    private readonly IWorkOrderService _workOrders;
    private readonly ISiteScopeProvider _scope;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IDateTimeProvider _clock;
    private readonly IAuditLogger _audit;
    private readonly ICurrentUser _currentUser;

    public ServiceRequestService(
        IServiceRequestRepository requests,
        IHelpdeskConfigurationRepository configuration,
        IHelpdeskAgentDirectory agents,
        ISiteRepository sites,
        ILocationRepository locations,
        IAssetRepository assets,
        IWorkOrderService workOrders,
        ISiteScopeProvider scope,
        IUnitOfWork unitOfWork,
        IDateTimeProvider clock,
        IAuditLogger audit,
        ICurrentUser currentUser)
    {
        _requests = requests;
        _configuration = configuration;
        _agents = agents;
        _sites = sites;
        _locations = locations;
        _assets = assets;
        _workOrders = workOrders;
        _scope = scope;
        _unitOfWork = unitOfWork;
        _clock = clock;
        _audit = audit;
        _currentUser = currentUser;
    }

    /// <summary>On the helpdesk, as opposed to someone raising their own ticket.</summary>
    private bool IsStaff =>
        _currentUser.HasPermission(Permissions.Helpdesk.Assign) || _currentUser.HasPermission(Permissions.Helpdesk.Resolve);

    // -----------------------------------------------------------------
    // Reads
    // -----------------------------------------------------------------

    public async Task<Result<PagedResult<ServiceRequestSummaryResponse>>> SearchAsync(ServiceRequestSearchQuery query, CancellationToken cancellationToken = default)
    {
        var scope = await _scope.GetCurrentAsync(cancellationToken);
        var page = await _requests.SearchAsync(new ServiceRequestSearchCriteria
        {
            Query = query,
            Scope = scope,
            RequesterUserId = IsStaff ? null : _currentUser.UserId ?? Guid.Empty,
            AssignedToUserId = query.AssignedToMe ? _currentUser.UserId : null,
            UtcNow = _clock.UtcNow
        }, cancellationToken);

        return Result<PagedResult<ServiceRequestSummaryResponse>>.Success(page);
    }

    public async Task<Result<ServiceRequestDetailResponse>> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var request = await FindVisibleAsync(id, cancellationToken);
        return request is null ? NotFound() : await DetailAsync(request, cancellationToken);
    }

    public async Task<Result<IReadOnlyList<HelpdeskSiteResponse>>> ListSitesAsync(CancellationToken cancellationToken = default)
    {
        var sites = await _sites.ListActiveAsync(cancellationToken);
        return Result<IReadOnlyList<HelpdeskSiteResponse>>.Success(
            sites.Select(s => new HelpdeskSiteResponse { Id = s.Id, Code = s.Code, Name = s.Name }).ToList());
    }

    public async Task<Result<IReadOnlyList<HelpdeskSiteResponse>>> ListLocationsAsync(Guid siteId, CancellationToken cancellationToken = default)
    {
        var locations = await _locations.ListBySiteAsync(siteId, includeInactive: false, cancellationToken);
        return Result<IReadOnlyList<HelpdeskSiteResponse>>.Success(
            locations.Select(l => new HelpdeskSiteResponse { Id = l.Id, Code = l.Code, Name = l.Path == l.Code ? l.Name : $"{l.Name} ({l.Path})" }).ToList());
    }

    public async Task<Result<IReadOnlyList<AssigneeResponse>>> ListAgentsAsync(Guid siteId, CancellationToken cancellationToken = default)
    {
        var scope = await _scope.GetCurrentAsync(cancellationToken);
        return scope.Includes(siteId)
            ? Result<IReadOnlyList<AssigneeResponse>>.Success(await _agents.ListForSiteAsync(siteId, cancellationToken))
            : Result<IReadOnlyList<AssigneeResponse>>.NotFound(ErrorCodes.SiteNotFound, "That site does not exist.");
    }

    // -----------------------------------------------------------------
    // Raising
    // -----------------------------------------------------------------

    public async Task<Result<ServiceRequestDetailResponse>> CreateAsync(CreateServiceRequestRequest request, CancellationToken cancellationToken = default)
    {
        var category = await _configuration.FindCategoryAsync(request.CategoryId, cancellationToken);
        if (category is null)
        {
            return Invalid("categoryId", ErrorCodes.RequestCategoryNotFound, "Choose what the request is about.");
        }

        if (!category.IsActive)
        {
            return Invalid("categoryId", ErrorCodes.RequestCategoryInactive, "That category is no longer in use.");
        }

        // Anyone may raise a ticket at any active site: the person reporting a leak in a
        // building they are visiting has no site assignment there, and should not need one.
        var site = await _sites.FindByIdAsync(request.SiteId, cancellationToken);
        if (site is null || !site.IsActive)
        {
            return Invalid("siteId", ErrorCodes.SiteNotFound, "Choose the site the request is about.");
        }

        if (request.LocationId is { } locationId)
        {
            var location = await _locations.FindByIdAsync(locationId, cancellationToken);
            if (location is null || location.SiteId != site.Id)
            {
                return Invalid("locationId", ErrorCodes.LocationInOtherSite, "The location must be at the chosen site.");
            }
        }

        if (request.AssetId is { } assetId)
        {
            var asset = await _assets.FindByIdAsync(assetId, cancellationToken);
            if (asset is null || asset.SiteId != site.Id)
            {
                return Invalid("assetId", ErrorCodes.AssetNotFound, "The asset must be at the chosen site.");
            }
        }

        // A requester does not choose their own urgency; the category sets it and the
        // helpdesk can change it on triage.
        var priority = IsStaff && request.Priority is { } chosen ? chosen : category.DefaultPriority;
        var policy = await _configuration.FindPolicyAsync(category.Id, priority, cancellationToken);
        var now = _clock.UtcNow;

        var ticket = new ServiceRequest
        {
            Id = Guid.NewGuid(),
            Title = request.Title.Trim(),
            Description = Clean(request.Description),
            SiteId = site.Id,
            LocationId = request.LocationId,
            AssetId = request.AssetId,
            CategoryId = category.Id,
            Priority = priority,
            RequesterUserId = _currentUser.UserId,
            RequesterEmail = _currentUser.Email
        };

        ticket.SetTargets(now, policy?.ResponseMinutes, policy?.ResolutionMinutes);
        _requests.Add(ticket);

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await DetailAsync(ticket, cancellationToken);
    }

    // -----------------------------------------------------------------
    // The state machine
    // -----------------------------------------------------------------

    public async Task<Result<ServiceRequestDetailResponse>> ApplyAsync(Guid id, ServiceRequestAction action, ServiceRequestActionRequest request, CancellationToken cancellationToken = default)
    {
        var ticket = await FindVisibleAsync(id, cancellationToken);
        if (ticket is null)
        {
            return NotFound();
        }

        if (!ticket.CanApply(action))
        {
            return Result<ServiceRequestDetailResponse>.Conflict(
                ErrorCodes.ServiceRequestInvalidTransition,
                $"A request that is {ticket.Status} cannot be {ServiceRequest.Describe(action)}.");
        }

        if (!MayApply(ticket, action))
        {
            return Result<ServiceRequestDetailResponse>.Forbidden(
                action is ServiceRequestAction.Assign or ServiceRequestAction.Cancel ? ErrorCodes.PermissionDenied : ErrorCodes.ServiceRequestNotAssignee,
                "You cannot do that to this request.");
        }

        var notes = Clean(request.Notes);
        if (notes is null && action is ServiceRequestAction.Resolve or ServiceRequestAction.Reopen)
        {
            return Invalid("notes", ErrorCodes.ReasonRequired, action == ServiceRequestAction.Resolve
                ? "Say how the request was resolved — the requester sees this."
                : "Say why the request is being reopened.");
        }

        var now = _clock.UtcNow;

        if (action == ServiceRequestAction.Assign)
        {
            if (request.AssigneeUserId is not { } assignee || !await _agents.CanBeAssignedAsync(assignee, ticket.SiteId, cancellationToken))
            {
                return Invalid("assigneeUserId", ErrorCodes.ServiceRequestInvalidAssignee, "That person cannot take helpdesk tickets at this site.");
            }

            ticket.AssignedToUserId = assignee;
        }

        ticket.Apply(action, now, notes);

        // Notes on any other move become a comment, so the reason is in the thread where
        // the requester reads it. Cancelling and reopening are public; the rest are internal.
        if (notes is not null && action != ServiceRequestAction.Resolve)
        {
            _requests.AddComment(Comment(ticket, $"{Capitalise(ServiceRequest.Describe(action))}: {notes}", isInternal: action is not (ServiceRequestAction.Cancel or ServiceRequestAction.Reopen), now));
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await DetailAsync(ticket, cancellationToken);
    }

    public async Task<Result<ServiceRequestDetailResponse>> AddCommentAsync(Guid id, AddRequestCommentRequest request, CancellationToken cancellationToken = default)
    {
        var ticket = await FindVisibleAsync(id, cancellationToken);
        if (ticket is null)
        {
            return NotFound();
        }

        if (ticket.IsTerminal)
        {
            return Result<ServiceRequestDetailResponse>.Conflict(ErrorCodes.ServiceRequestInvalidTransition, "This request is closed.");
        }

        if (request.IsInternal && !IsStaff)
        {
            return Result<ServiceRequestDetailResponse>.Forbidden(ErrorCodes.InternalCommentNotAllowed, "Only the helpdesk can add internal notes.");
        }

        var now = _clock.UtcNow;
        _requests.AddComment(Comment(ticket, request.Body.Trim(), request.IsInternal, now));

        var fromRequester = ticket.RequesterUserId == _currentUser.UserId;

        // The requester answering is what the ticket was waiting for: the clock restarts.
        if (fromRequester && ticket.Status == ServiceRequestStatus.AwaitingRequester)
        {
            ticket.Apply(ServiceRequestAction.Resume, now);
        }
        else if (IsStaff && !request.IsInternal && !fromRequester)
        {
            ticket.MarkResponded(now);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await DetailAsync(ticket, cancellationToken);
    }

    public async Task<Result<ServiceRequestDetailResponse>> RateAsync(Guid id, RateServiceRequestRequest request, CancellationToken cancellationToken = default)
    {
        var ticket = await FindVisibleAsync(id, cancellationToken);
        if (ticket is null)
        {
            return NotFound();
        }

        if (ticket.RequesterUserId != _currentUser.UserId)
        {
            return Result<ServiceRequestDetailResponse>.Forbidden(ErrorCodes.PermissionDenied, "Only the person who raised the request can rate it.");
        }

        if (ticket.Status is not (ServiceRequestStatus.Resolved or ServiceRequestStatus.Closed) || ticket.SatisfactionRating is not null)
        {
            return Result<ServiceRequestDetailResponse>.Conflict(ErrorCodes.ServiceRequestInvalidTransition, "A request can be rated once, after it is resolved.");
        }

        ticket.Rate(request.Rating, request.Comment);

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await DetailAsync(ticket, cancellationToken);
    }

    public async Task<Result<ServiceRequestDetailResponse>> EscalateAsync(Guid id, EscalateServiceRequestRequest request, CancellationToken cancellationToken = default)
    {
        var ticket = await FindVisibleAsync(id, cancellationToken);
        if (ticket is null)
        {
            return NotFound();
        }

        if (!_currentUser.HasPermission(Permissions.Helpdesk.Assign) || !_currentUser.HasPermission(Permissions.Maintenance.Create))
        {
            return Result<ServiceRequestDetailResponse>.Forbidden(ErrorCodes.PermissionDenied, "Escalating needs both helpdesk.assign and maintenance.create.");
        }

        if (ticket.WorkOrderId is not null)
        {
            return Result<ServiceRequestDetailResponse>.Conflict(ErrorCodes.ServiceRequestAlreadyEscalated, "This request already has a work order.");
        }

        if (ticket.IsFinished)
        {
            return Result<ServiceRequestDetailResponse>.Conflict(ErrorCodes.ServiceRequestInvalidTransition, "A resolved or closed request cannot be escalated.");
        }

        var created = await _workOrders.CreateAsync(new CreateWorkOrderRequest
        {
            Title = Clean(request.Title) ?? ticket.Title,
            Description = Clean(request.Description) ?? $"From {ticket.Reference}. {ticket.Description}".Trim(),
            Type = WorkOrderType.Reactive,
            Priority = request.Priority ?? ticket.Priority,
            SiteId = ticket.SiteId,
            AssetId = ticket.AssetId,
            LocationId = ticket.LocationId,
            ServiceRequestId = ticket.Id
        }, cancellationToken);

        if (!created.Succeeded)
        {
            return Result<ServiceRequestDetailResponse>.FailureFrom(created);
        }

        var now = _clock.UtcNow;
        ticket.WorkOrderId = created.Value!.Id;
        ticket.MarkResponded(now);

        if (ticket.Status is ServiceRequestStatus.New or ServiceRequestStatus.Assigned)
        {
            ticket.Apply(ServiceRequestAction.Start, now);
        }

        _requests.AddComment(Comment(ticket, $"Passed to maintenance as {created.Value.Reference}. This request is resolved when that work is completed.", isInternal: false, now));

        _audit.Write(new AuditEntry
        {
            EventType = AuditEvents.ServiceRequestEscalated,
            UserId = _currentUser.UserId,
            ActorEmail = _currentUser.Email,
            EntityType = nameof(ServiceRequest),
            EntityId = ticket.Id.ToString(),
            Details = new Dictionary<string, object?> { ["reference"] = ticket.Reference, ["workOrder"] = created.Value.Reference }
        });

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await DetailAsync(ticket, cancellationToken);
    }

    // -----------------------------------------------------------------
    // Rules
    // -----------------------------------------------------------------

    private bool IsRequester(ServiceRequest ticket) => ticket.RequesterUserId is { } r && r == _currentUser.UserId;

    private bool IsAssigneeOrDispatcher(ServiceRequest ticket) =>
        _currentUser.HasPermission(Permissions.Helpdesk.Assign) ||
        (ticket.AssignedToUserId is { } a && a == _currentUser.UserId);

    /// <summary>Who may make which move, beyond what the transition table allows.</summary>
    private bool MayApply(ServiceRequest ticket, ServiceRequestAction action) => action switch
    {
        ServiceRequestAction.Assign => _currentUser.HasPermission(Permissions.Helpdesk.Assign),

        // Working a ticket: the assignee, or someone who dispatches. An unassigned ticket
        // can be picked up by anyone who resolves.
        _ when WorkActions.Contains(action) =>
            _currentUser.HasPermission(Permissions.Helpdesk.Resolve) &&
            (ticket.AssignedToUserId is null || IsAssigneeOrDispatcher(ticket)),

        ServiceRequestAction.Reopen or ServiceRequestAction.Close =>
            IsRequester(ticket) || _currentUser.HasPermission(Permissions.Helpdesk.Resolve),

        // The requester may withdraw a ticket nobody has started on; after that it is the
        // helpdesk's call.
        ServiceRequestAction.Cancel =>
            _currentUser.HasPermission(Permissions.Helpdesk.Assign) ||
            (IsRequester(ticket) && ticket.Status is ServiceRequestStatus.New or ServiceRequestStatus.Assigned),

        _ => false
    };

    private async Task<ServiceRequest?> FindVisibleAsync(Guid id, CancellationToken cancellationToken)
    {
        var ticket = await _requests.FindByIdAsync(id, cancellationToken);
        if (ticket is null)
        {
            return null;
        }

        if (IsRequester(ticket))
        {
            return ticket;
        }

        if (!IsStaff)
        {
            return null;
        }

        var scope = await _scope.GetCurrentAsync(cancellationToken);
        return scope.Includes(ticket.SiteId) ? ticket : null;
    }

    private async Task<Result<ServiceRequestDetailResponse>> DetailAsync(ServiceRequest ticket, CancellationToken cancellationToken)
    {
        var detail = await _requests.GetDetailAsync(ticket.Id, _clock.UtcNow, cancellationToken);
        if (detail is null)
        {
            return NotFound();
        }

        var staff = IsStaff;
        var available = Enum.GetValues<ServiceRequestAction>().Where(a => ticket.CanApply(a) && MayApply(ticket, a)).ToList();

        return Result<ServiceRequestDetailResponse>.Success(detail with
        {
            Comments = staff ? detail.Comments : detail.Comments.Where(c => !c.IsInternal).ToList(),
            AvailableActions = available,
            CanComment = !ticket.IsTerminal,
            CanCommentInternally = staff && !ticket.IsTerminal,
            CanRate = IsRequester(ticket) && ticket.SatisfactionRating is null &&
                      ticket.Status is ServiceRequestStatus.Resolved or ServiceRequestStatus.Closed,
            CanEscalate = ticket.WorkOrderId is null && !ticket.IsFinished &&
                          _currentUser.HasPermission(Permissions.Helpdesk.Assign) &&
                          _currentUser.HasPermission(Permissions.Maintenance.Create)
        });
    }

    private RequestComment Comment(ServiceRequest ticket, string body, bool isInternal, DateTime now) => new()
    {
        Id = Guid.NewGuid(),
        ServiceRequestId = ticket.Id,
        AuthorUserId = _currentUser.UserId,
        ActorEmail = _currentUser.Email,
        Body = body,
        IsInternal = isInternal,
        CreatedAtUtc = now
    };

    private static Result<ServiceRequestDetailResponse> NotFound() =>
        Result<ServiceRequestDetailResponse>.NotFound(ErrorCodes.ServiceRequestNotFound, "That request does not exist.");

    private static Result<ServiceRequestDetailResponse> Invalid(string field, string code, string message) =>
        Result<ServiceRequestDetailResponse>.Invalid(code, message, new Dictionary<string, string[]> { [field] = new[] { message } });

    private static string Capitalise(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>
/// Completing a work order raised from a ticket resolves the ticket. Joins the work
/// order's unit of work, so the two change together or not at all.
/// </summary>
public sealed class ServiceRequestLink : IServiceRequestLink
{
    private readonly IServiceRequestRepository _requests;
    private readonly ICurrentUser _currentUser;

    public ServiceRequestLink(IServiceRequestRepository requests, ICurrentUser currentUser)
    {
        _requests = requests;
        _currentUser = currentUser;
    }

    public async Task ResolveFromWorkOrderAsync(Guid serviceRequestId, string workOrderReference, string? completionNotes, DateTime utcNow, CancellationToken cancellationToken = default)
    {
        var ticket = await _requests.FindByIdAsync(serviceRequestId, cancellationToken);
        if (ticket is null || !ticket.CanApply(ServiceRequestAction.Resolve))
        {
            return;
        }

        var notes = string.IsNullOrWhiteSpace(completionNotes)
            ? $"Resolved by {workOrderReference}."
            : $"Resolved by {workOrderReference}: {completionNotes.Trim()}";

        ticket.Apply(ServiceRequestAction.Resolve, utcNow, notes);

        _requests.AddComment(new RequestComment
        {
            Id = Guid.NewGuid(),
            ServiceRequestId = ticket.Id,
            AuthorUserId = _currentUser.UserId,
            ActorEmail = _currentUser.Email,
            Body = notes,
            IsInternal = false,
            CreatedAtUtc = utcNow
        });
    }
}

/// <summary>Closes resolved tickets nobody reopened. Run by the helpdesk scheduler.</summary>
public sealed class HelpdeskHousekeeping : IHelpdeskHousekeeping
{
    private const int BatchSize = 500;

    private readonly IServiceRequestRepository _requests;
    private readonly IUnitOfWork _unitOfWork;
    private readonly HelpdeskOptions _options;

    public HelpdeskHousekeeping(IServiceRequestRepository requests, IUnitOfWork unitOfWork, HelpdeskOptions options)
    {
        _requests = requests;
        _unitOfWork = unitOfWork;
        _options = options;
    }

    public async Task<int> CloseResolvedAsync(DateTime utcNow, CancellationToken cancellationToken = default)
    {
        var stale = await _requests.ListResolvedBeforeAsync(utcNow - _options.AutoCloseAfter, BatchSize, cancellationToken);

        foreach (var ticket in stale)
        {
            ticket.Apply(ServiceRequestAction.Close, utcNow);
        }

        if (stale.Count > 0)
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return stale.Count;
    }
}
