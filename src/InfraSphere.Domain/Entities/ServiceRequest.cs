using InfraSphere.Domain.Common;
using InfraSphere.Domain.Enums;

namespace InfraSphere.Domain.Entities;

/// <summary>
/// A helpdesk ticket: someone reporting a problem or asking for something.
/// </summary>
/// <remarks>
/// <para><b>The SLA clock pauses.</b> Time spent waiting on the requester or on parts does
/// not count against the targets, so elapsed time is not <c>now - created</c>: it is that,
/// less <see cref="PausedMinutes"/>, less the current pause if one is open. The targets are
/// copied from the SLA policy when the ticket is raised, so a later policy change does not
/// move goalposts on work already in flight.</para>
/// <para><b>Status moves only through <see cref="Apply"/>,</b> against
/// <see cref="Transitions"/>, exactly as on a work order.</para>
/// </remarks>
public class ServiceRequest : AuditableEntity
{
    public const string InvalidTransitionCode = "service_request.invalid_transition";

    public static IReadOnlyDictionary<(ServiceRequestStatus From, ServiceRequestAction Action), ServiceRequestStatus> Transitions { get; } =
        new Dictionary<(ServiceRequestStatus, ServiceRequestAction), ServiceRequestStatus>
        {
            [(ServiceRequestStatus.New, ServiceRequestAction.Assign)] = ServiceRequestStatus.Assigned,
            [(ServiceRequestStatus.New, ServiceRequestAction.Start)] = ServiceRequestStatus.InProgress,
            [(ServiceRequestStatus.New, ServiceRequestAction.Resolve)] = ServiceRequestStatus.Resolved,
            [(ServiceRequestStatus.New, ServiceRequestAction.Cancel)] = ServiceRequestStatus.Cancelled,

            [(ServiceRequestStatus.Assigned, ServiceRequestAction.Assign)] = ServiceRequestStatus.Assigned,
            [(ServiceRequestStatus.Assigned, ServiceRequestAction.Start)] = ServiceRequestStatus.InProgress,
            [(ServiceRequestStatus.Assigned, ServiceRequestAction.Resolve)] = ServiceRequestStatus.Resolved,
            [(ServiceRequestStatus.Assigned, ServiceRequestAction.Cancel)] = ServiceRequestStatus.Cancelled,

            [(ServiceRequestStatus.InProgress, ServiceRequestAction.Assign)] = ServiceRequestStatus.InProgress,
            [(ServiceRequestStatus.InProgress, ServiceRequestAction.AwaitRequester)] = ServiceRequestStatus.AwaitingRequester,
            [(ServiceRequestStatus.InProgress, ServiceRequestAction.AwaitParts)] = ServiceRequestStatus.AwaitingParts,
            [(ServiceRequestStatus.InProgress, ServiceRequestAction.Resolve)] = ServiceRequestStatus.Resolved,
            [(ServiceRequestStatus.InProgress, ServiceRequestAction.Cancel)] = ServiceRequestStatus.Cancelled,

            [(ServiceRequestStatus.AwaitingRequester, ServiceRequestAction.Resume)] = ServiceRequestStatus.InProgress,
            [(ServiceRequestStatus.AwaitingRequester, ServiceRequestAction.Resolve)] = ServiceRequestStatus.Resolved,
            [(ServiceRequestStatus.AwaitingRequester, ServiceRequestAction.Cancel)] = ServiceRequestStatus.Cancelled,

            [(ServiceRequestStatus.AwaitingParts, ServiceRequestAction.Resume)] = ServiceRequestStatus.InProgress,
            [(ServiceRequestStatus.AwaitingParts, ServiceRequestAction.Resolve)] = ServiceRequestStatus.Resolved,
            [(ServiceRequestStatus.AwaitingParts, ServiceRequestAction.Cancel)] = ServiceRequestStatus.Cancelled,

            [(ServiceRequestStatus.Resolved, ServiceRequestAction.Reopen)] = ServiceRequestStatus.InProgress,
            [(ServiceRequestStatus.Resolved, ServiceRequestAction.Close)] = ServiceRequestStatus.Closed
        };

    public Guid Id { get; set; }

    /// <summary>Sequential, assigned by the database. Shown as SR-000123.</summary>
    public long Number { get; set; }

    public string Title { get; set; } = string.Empty;

    public string? Description { get; set; }

    public Guid SiteId { get; set; }

    public Site Site { get; set; } = null!;

    public Guid? LocationId { get; set; }

    public Location? Location { get; set; }

    public Guid? AssetId { get; set; }

    public Asset? Asset { get; set; }

    public Guid CategoryId { get; set; }

    public RequestCategory Category { get; set; } = null!;

    public WorkOrderPriority Priority { get; set; } = WorkOrderPriority.Medium;

    public ServiceRequestStatus Status { get; private set; } = ServiceRequestStatus.New;

    /// <summary>Who raised it. Requesters see their own tickets and nobody else's.</summary>
    public Guid? RequesterUserId { get; set; }

    public User? RequesterUser { get; set; }

    public string? RequesterEmail { get; set; }

    public Guid? AssignedToUserId { get; set; }

    public User? AssignedToUser { get; set; }

    /// <summary>Copied from the SLA policy when raised. Null when no policy applied.</summary>
    public int? ResponseTargetMinutes { get; set; }

    public int? ResolutionTargetMinutes { get; set; }

    /// <summary>Stored so "which tickets are late" is an indexed comparison, not arithmetic per row.</summary>
    public DateTime? ResponseDueAtUtc { get; private set; }

    /// <summary>
    /// The resolution deadline as of the last completed pause. A running pause moves it
    /// further — see <see cref="CurrentResolutionDueAtUtc"/> — and banks into it when it ends.
    /// </summary>
    public DateTime? ResolutionDueAtUtc { get; private set; }

    public DateTime? FirstRespondedAtUtc { get; private set; }

    public DateTime? ResolvedAtUtc { get; private set; }

    public string? ResolutionNotes { get; private set; }

    public DateTime? ClosedAtUtc { get; private set; }

    public DateTime? CancelledAtUtc { get; private set; }

    /// <summary>Total time spent paused, in completed pauses.</summary>
    public int PausedMinutes { get; private set; }

    /// <summary>Set while the ticket is waiting on the requester or on parts.</summary>
    public DateTime? PausedSinceUtc { get; private set; }

    /// <summary>The work order this ticket was escalated into. Completing it resolves the ticket.</summary>
    public Guid? WorkOrderId { get; set; }

    public int? SatisfactionRating { get; private set; }

    public string? SatisfactionComment { get; private set; }

    public uint Version { get; set; }

    public ICollection<RequestComment> Comments { get; set; } = new List<RequestComment>();

    public string Reference => FormatNumber(Number);

    public bool IsTerminal => Status is ServiceRequestStatus.Closed or ServiceRequestStatus.Cancelled;

    public bool IsPaused => PausedSinceUtc is not null;

    /// <summary>Resolved or beyond: the resolution clock has stopped for good.</summary>
    public bool IsFinished => Status is ServiceRequestStatus.Resolved or ServiceRequestStatus.Closed or ServiceRequestStatus.Cancelled;

    public static string FormatNumber(long number) => $"SR-{number:000000}";

    public bool CanApply(ServiceRequestAction action) => Transitions.ContainsKey((Status, action));

    /// <summary>Minutes of SLA time used up to <paramref name="utcNow"/> (or resolution), pauses excluded.</summary>
    public int ElapsedActiveMinutes(DateTime utcNow)
    {
        var end = ResolvedAtUtc ?? CancelledAtUtc ?? utcNow;
        var openPause = PausedSinceUtc is { } since ? (int)Math.Max(0, (end - since).TotalMinutes) : 0;
        return (int)Math.Max(0, (end - CreatedAtUtc).TotalMinutes - PausedMinutes - openPause);
    }

    /// <summary>
    /// Fixes the targets and deadlines when the ticket is raised. The policy may change
    /// later; this ticket keeps the promise it was made.
    /// </summary>
    public void SetTargets(DateTime raisedAtUtc, int? responseMinutes, int? resolutionMinutes)
    {
        CreatedAtUtc = raisedAtUtc;
        ResponseTargetMinutes = responseMinutes;
        ResolutionTargetMinutes = resolutionMinutes;
        ResponseDueAtUtc = responseMinutes is { } r ? raisedAtUtc.AddMinutes(r) : null;
        ResolutionDueAtUtc = resolutionMinutes is { } m ? raisedAtUtc.AddMinutes(m) : null;
    }

    /// <summary>
    /// When resolution falls due right now: the stored deadline, moved out by a pause that
    /// is still running. Open-ended while paused — "target, plus however long the wait is".
    /// </summary>
    public DateTime? CurrentResolutionDueAtUtc(DateTime utcNow) =>
        ResolutionDueAtUtc is not { } due
            ? null
            : PausedSinceUtc is { } since ? due.AddMinutes(Math.Max(0, (utcNow - since).TotalMinutes)) : due;

    /// <summary>Responded late, or not yet responded and the target has passed.</summary>
    public bool IsResponseBreached(DateTime utcNow) =>
        ResponseDueAtUtc is { } due && (FirstRespondedAtUtc ?? (IsTerminal ? due : utcNow)) > due;

    public bool IsResolutionBreached(DateTime utcNow) =>
        ResolutionTargetMinutes is { } m && ElapsedActiveMinutes(utcNow) > m;

    /// <summary>The first sign a person on the helpdesk has picked the ticket up.</summary>
    public void MarkResponded(DateTime utcNow) => FirstRespondedAtUtc ??= utcNow;

    /// <exception cref="DomainException">The action is not allowed from the current status.</exception>
    public ServiceRequestStatus Apply(ServiceRequestAction action, DateTime utcNow, string? notes = null)
    {
        if (!Transitions.TryGetValue((Status, action), out var target))
        {
            throw new DomainException(InvalidTransitionCode, $"A request that is {Status} cannot be {Describe(action)}.");
        }

        var from = Status;

        // Closing a pause banks its minutes; opening one starts the stopwatch.
        if (PausedSinceUtc is { } since && target is not (ServiceRequestStatus.AwaitingRequester or ServiceRequestStatus.AwaitingParts))
        {
            var paused = (int)Math.Max(0, (utcNow - since).TotalMinutes);
            PausedMinutes += paused;
            PausedSinceUtc = null;
            ResolutionDueAtUtc = ResolutionDueAtUtc?.AddMinutes(paused);
        }

        if (target is ServiceRequestStatus.AwaitingRequester or ServiceRequestStatus.AwaitingParts)
        {
            PausedSinceUtc ??= utcNow;
        }

        Status = target;

        switch (action)
        {
            case ServiceRequestAction.Assign:
            case ServiceRequestAction.Start:
            case ServiceRequestAction.AwaitRequester:
            case ServiceRequestAction.AwaitParts:
                MarkResponded(utcNow);
                break;
            case ServiceRequestAction.Resolve:
                MarkResponded(utcNow);
                ResolvedAtUtc = utcNow;
                ResolutionNotes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
                break;
            case ServiceRequestAction.Reopen:
                ResolvedAtUtc = null;
                ResolutionNotes = null;
                break;
            case ServiceRequestAction.Close:
                ClosedAtUtc = utcNow;
                break;
            case ServiceRequestAction.Cancel:
                CancelledAtUtc = utcNow;
                break;
        }

        return from;
    }

    /// <summary>The requester's verdict. Once, after resolution.</summary>
    /// <exception cref="DomainException">Not resolved yet, already rated, or the score is out of range.</exception>
    public void Rate(int rating, string? comment)
    {
        if (Status is not (ServiceRequestStatus.Resolved or ServiceRequestStatus.Closed))
        {
            throw new DomainException(InvalidTransitionCode, "A request can be rated once it is resolved.");
        }

        if (SatisfactionRating is not null)
        {
            throw new DomainException(InvalidTransitionCode, "This request has already been rated.");
        }

        if (rating is < 1 or > 5)
        {
            throw new DomainException(InvalidTransitionCode, "Ratings run from 1 to 5.");
        }

        SatisfactionRating = rating;
        SatisfactionComment = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim();
    }

    public static string Describe(ServiceRequestAction action) => action switch
    {
        ServiceRequestAction.Assign => "assigned",
        ServiceRequestAction.Start => "started",
        ServiceRequestAction.AwaitRequester => "put on hold for the requester",
        ServiceRequestAction.AwaitParts => "put on hold for parts",
        ServiceRequestAction.Resume => "resumed",
        ServiceRequestAction.Resolve => "resolved",
        ServiceRequestAction.Reopen => "reopened",
        ServiceRequestAction.Close => "closed",
        ServiceRequestAction.Cancel => "cancelled",
        _ => action.ToString().ToLowerInvariant()
    };
}

/// <summary>What a request is about. Drives routing and the default SLA.</summary>
public class RequestCategory : AuditableEntity
{
    public Guid Id { get; set; }

    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    public WorkOrderPriority DefaultPriority { get; set; } = WorkOrderPriority.Medium;

    public bool IsActive { get; set; } = true;
}

/// <summary>
/// Response and resolution targets for a priority, for one category or — with no
/// category — for everything without a more specific policy.
/// </summary>
public class SlaPolicy : AuditableEntity
{
    public Guid Id { get; set; }

    public Guid? CategoryId { get; set; }

    public RequestCategory? Category { get; set; }

    public WorkOrderPriority Priority { get; set; }

    public int ResponseMinutes { get; set; }

    public int ResolutionMinutes { get; set; }
}

/// <summary>A message on a ticket. Internal notes are never shown to the requester.</summary>
public class RequestComment
{
    public Guid Id { get; set; }

    public Guid ServiceRequestId { get; set; }

    public ServiceRequest ServiceRequest { get; set; } = null!;

    public Guid? AuthorUserId { get; set; }

    public User? AuthorUser { get; set; }

    public string? ActorEmail { get; set; }

    public string Body { get; set; } = string.Empty;

    public bool IsInternal { get; set; }

    public DateTime CreatedAtUtc { get; set; }
}
