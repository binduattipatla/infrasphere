using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Compliance;
using InfraSphere.Application.DTOs.Maintenance;
using InfraSphere.Domain.Constants;
using InfraSphere.Domain.Entities;
using InfraSphere.Domain.Enums;

namespace InfraSphere.Application.Services;

/// <summary>
/// Statutory obligations and the evidence that they were met.
/// </summary>
/// <remarks>
/// Site-scoped like assets. An obligation's status is computed from its due date and last
/// outcome; an attestation is the only thing that moves either. A failed check can raise a
/// corrective work order in the same call, so the failure and the fix are linked from the
/// start.
/// </remarks>
public sealed class ComplianceService : IComplianceService
{
    private readonly IComplianceRepository _obligations;
    private readonly IAuditTrailRepository _auditTrail;
    private readonly IAssetRepository _assets;
    private readonly ISiteRepository _sites;
    private readonly IUserRepository _users;
    private readonly IWorkOrderService _workOrders;
    private readonly ISiteScopeProvider _scope;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IDateTimeProvider _clock;
    private readonly IAuditLogger _audit;
    private readonly ICurrentUser _currentUser;

    public ComplianceService(
        IComplianceRepository obligations,
        IAuditTrailRepository auditTrail,
        IAssetRepository assets,
        ISiteRepository sites,
        IUserRepository users,
        IWorkOrderService workOrders,
        ISiteScopeProvider scope,
        IUnitOfWork unitOfWork,
        IDateTimeProvider clock,
        IAuditLogger audit,
        ICurrentUser currentUser)
    {
        _obligations = obligations;
        _auditTrail = auditTrail;
        _assets = assets;
        _sites = sites;
        _users = users;
        _workOrders = workOrders;
        _scope = scope;
        _unitOfWork = unitOfWork;
        _clock = clock;
        _audit = audit;
        _currentUser = currentUser;
    }

    private DateOnly Today => DateOnly.FromDateTime(_clock.UtcNow);

    public async Task<Result<PagedResult<ObligationSummaryResponse>>> SearchAsync(ObligationSearchQuery query, CancellationToken cancellationToken = default)
    {
        var scope = await _scope.GetCurrentAsync(cancellationToken);
        if (query.SiteId is { } siteId && !scope.Includes(siteId))
        {
            return Result<PagedResult<ObligationSummaryResponse>>.Success(PagedResult<ObligationSummaryResponse>.Empty(query.Page, query.PageSize));
        }

        return Result<PagedResult<ObligationSummaryResponse>>.Success(await _obligations.SearchAsync(query, scope, Today, cancellationToken));
    }

    public async Task<Result<ComplianceSummaryResponse>> SummariseAsync(CancellationToken cancellationToken = default)
    {
        var scope = await _scope.GetCurrentAsync(cancellationToken);
        return Result<ComplianceSummaryResponse>.Success(await _obligations.SummariseAsync(scope, Today, cancellationToken));
    }

    public async Task<Result<ObligationDetailResponse>> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var scope = await _scope.GetCurrentAsync(cancellationToken);
        var detail = await _obligations.GetDetailAsync(id, Today, cancellationToken);
        return detail is null || !scope.Includes(detail.SiteId) ? NotFound() : Result<ObligationDetailResponse>.Success(detail);
    }

    public async Task<Result<ObligationDetailResponse>> CreateAsync(CreateObligationRequest request, CancellationToken cancellationToken = default)
    {
        var scope = await _scope.GetCurrentAsync(cancellationToken);
        if (!scope.Includes(request.SiteId))
        {
            return Result<ObligationDetailResponse>.Forbidden(ErrorCodes.SiteOutOfScope, "You do not have access to that site.");
        }

        if (await _sites.FindByIdAsync(request.SiteId, cancellationToken) is null)
        {
            return Result<ObligationDetailResponse>.NotFound(ErrorCodes.SiteNotFound, "That site does not exist.");
        }

        var code = request.Code.Trim().ToUpperInvariant();
        if (await _obligations.CodeExistsAsync(code, cancellationToken))
        {
            return Result<ObligationDetailResponse>.Conflict(ErrorCodes.ObligationCodeAlreadyInUse, $"An obligation with code {code} already exists.");
        }

        var invalid = await ValidateAsync(request, request.SiteId, cancellationToken);
        if (invalid is not null)
        {
            return invalid;
        }

        var obligation = new ComplianceObligation { Id = Guid.NewGuid(), Code = code, SiteId = request.SiteId, IsActive = true };
        Apply(obligation, request);
        _obligations.Add(obligation);

        Audit(AuditEvents.ObligationCreated, obligation, new() { ["code"] = code, ["regime"] = obligation.Regime });
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return await ReloadAsync(obligation.Id, cancellationToken);
    }

    public async Task<Result<ObligationDetailResponse>> UpdateAsync(Guid id, UpdateObligationRequest request, CancellationToken cancellationToken = default)
    {
        var obligation = await FindInScopeAsync(id, cancellationToken);
        if (obligation is null)
        {
            return NotFound();
        }

        var invalid = await ValidateAsync(request, obligation.SiteId, cancellationToken);
        if (invalid is not null)
        {
            return invalid;
        }

        var previousDue = obligation.NextDueOn;
        Apply(obligation, request);
        obligation.IsActive = request.IsActive;

        // Moving a due date by hand is how an overdue duty is made to look current, so it
        // is the one edit that always goes on the trail with before and after.
        Audit(AuditEvents.ObligationUpdated, obligation, new()
        {
            ["fromNextDueOn"] = previousDue.ToString("yyyy-MM-dd"),
            ["toNextDueOn"] = obligation.NextDueOn.ToString("yyyy-MM-dd"),
            ["isActive"] = obligation.IsActive
        });

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await ReloadAsync(obligation.Id, cancellationToken);
    }

    public async Task<Result<ObligationDetailResponse>> AttestAsync(Guid id, RecordAttestationRequest request, CancellationToken cancellationToken = default)
    {
        var obligation = await FindInScopeAsync(id, cancellationToken);
        if (obligation is null)
        {
            return NotFound();
        }

        if (request.PerformedOn > Today)
        {
            return Result<ObligationDetailResponse>.Invalid(ErrorCodes.AttestationInFuture, "A check cannot be recorded before it has happened.",
                new Dictionary<string, string[]> { ["performedOn"] = new[] { "Must be today or earlier." } });
        }

        Guid? workOrderId = null;
        if (request.Outcome == AttestationOutcome.Fail && request.RaiseWorkOrder)
        {
            if (!_currentUser.HasPermission(Permissions.Maintenance.Create))
            {
                return Result<ObligationDetailResponse>.Forbidden(ErrorCodes.PermissionDenied, "Raising a corrective work order needs maintenance.create.");
            }

            var raised = await _workOrders.CreateAsync(new CreateWorkOrderRequest
            {
                Title = $"Remedial: {obligation.Title}",
                Description = $"{obligation.Code} failed on {request.PerformedOn:yyyy-MM-dd} ({request.EvidenceReference}). {request.Notes}".Trim(),
                Type = WorkOrderType.Corrective,
                Priority = WorkOrderPriority.High,
                SiteId = obligation.SiteId,
                AssetId = obligation.AssetId
            }, cancellationToken);

            if (!raised.Succeeded)
            {
                return Result<ObligationDetailResponse>.FailureFrom(raised);
            }

            workOrderId = raised.Value!.Id;
        }

        var now = _clock.UtcNow;
        obligation.RecordOutcome(request.Outcome, request.PerformedOn);

        _obligations.AddAttestation(new ComplianceAttestation
        {
            Id = Guid.NewGuid(),
            ObligationId = obligation.Id,
            PerformedOn = request.PerformedOn,
            Outcome = request.Outcome,
            PerformedBy = Clean(request.PerformedBy),
            EvidenceReference = request.EvidenceReference.Trim(),
            Notes = Clean(request.Notes),
            WorkOrderId = workOrderId,
            AttestedByUserId = _currentUser.UserId,
            ActorEmail = _currentUser.Email,
            AttestedAtUtc = now
        });

        Audit(AuditEvents.ObligationAttested, obligation, new()
        {
            ["outcome"] = request.Outcome.ToString(),
            ["performedOn"] = request.PerformedOn.ToString("yyyy-MM-dd"),
            ["evidence"] = request.EvidenceReference.Trim(),
            ["nextDueOn"] = obligation.NextDueOn.ToString("yyyy-MM-dd")
        });

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await ReloadAsync(obligation.Id, cancellationToken);
    }

    public async Task<Result<PagedResult<AuditLogResponse>>> SearchAuditTrailAsync(AuditSearchQuery query, CancellationToken cancellationToken = default) =>
        Result<PagedResult<AuditLogResponse>>.Success(await _auditTrail.SearchAsync(query, cancellationToken));

    private async Task<Result<ObligationDetailResponse>?> ValidateAsync(ObligationFieldsRequest request, Guid siteId, CancellationToken cancellationToken)
    {
        if (request.AssetId is { } assetId)
        {
            var asset = await _assets.FindByIdAsync(assetId, cancellationToken);
            if (asset is null || asset.SiteId != siteId)
            {
                return Invalid("assetId", ErrorCodes.AssetNotFound, "The asset must be at the obligation's site.");
            }
        }

        if (request.OwnerUserId is { } ownerId && await _users.FindByIdAsync(ownerId, cancellationToken) is null)
        {
            return Invalid("ownerUserId", ErrorCodes.UserNotFound, "That person does not exist.");
        }

        return null;
    }

    private async Task<ComplianceObligation?> FindInScopeAsync(Guid id, CancellationToken cancellationToken)
    {
        var obligation = await _obligations.FindAsync(id, cancellationToken);
        if (obligation is null)
        {
            return null;
        }

        var scope = await _scope.GetCurrentAsync(cancellationToken);
        return scope.Includes(obligation.SiteId) ? obligation : null;
    }

    private static void Apply(ComplianceObligation obligation, ObligationFieldsRequest request)
    {
        obligation.Title = request.Title.Trim();
        obligation.Description = Clean(request.Description);
        obligation.Regime = request.Regime.Trim();
        obligation.Reference = Clean(request.Reference);
        obligation.AssetId = request.AssetId;
        obligation.OwnerUserId = request.OwnerUserId;
        obligation.IntervalUnit = request.IntervalUnit;
        obligation.IntervalValue = request.IntervalValue;
        obligation.NextDueOn = request.NextDueOn;
    }

    private void Audit(string eventType, ComplianceObligation obligation, Dictionary<string, object?> details) =>
        _audit.Write(new AuditEntry
        {
            EventType = eventType,
            UserId = _currentUser.UserId,
            ActorEmail = _currentUser.Email,
            EntityType = nameof(ComplianceObligation),
            EntityId = obligation.Id.ToString(),
            Details = details
        });

    private async Task<Result<ObligationDetailResponse>> ReloadAsync(Guid id, CancellationToken cancellationToken)
    {
        var detail = await _obligations.GetDetailAsync(id, Today, cancellationToken);
        return detail is null ? NotFound() : Result<ObligationDetailResponse>.Success(detail);
    }

    private static Result<ObligationDetailResponse> NotFound() =>
        Result<ObligationDetailResponse>.NotFound(ErrorCodes.ObligationNotFound, "That obligation does not exist.");

    private static Result<ObligationDetailResponse> Invalid(string field, string code, string message) =>
        Result<ObligationDetailResponse>.Invalid(code, message, new Dictionary<string, string[]> { [field] = new[] { message } });

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
