using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Vendors;
using InfraSphere.Domain.Constants;
using InfraSphere.Domain.Entities;
using InfraSphere.Domain.Enums;

namespace InfraSphere.Application.Services;

/// <summary>
/// Which vendor the caller works for, and whether a vendor may be given work — the vendor
/// side of the maintenance assignment path.
/// </summary>
/// <remarks>
/// A caller is a vendor user when their account is linked to a vendor contact. That link,
/// not a role name, is what scopes them: a vendor user sees their company's work and
/// nothing else, and the scope is applied as one predicate on
/// <c>work_orders.assigned_vendor_id</c> — the same pattern as site scoping on a different
/// column.
/// </remarks>
public sealed class VendorAccess : IVendorAccess
{
    private readonly IVendorRepository _vendors;
    private readonly ICurrentUser _currentUser;
    private bool _resolved;
    private Guid? _vendorId;

    public VendorAccess(IVendorRepository vendors, ICurrentUser currentUser)
    {
        _vendors = vendors;
        _currentUser = currentUser;
    }

    public async Task<Guid?> GetCallerVendorIdAsync(CancellationToken cancellationToken = default)
    {
        if (!_resolved)
        {
            _vendorId = _currentUser.UserId is { } userId ? await _vendors.FindVendorIdForUserAsync(userId, cancellationToken) : null;
            _resolved = true;
        }

        return _vendorId;
    }

    public async Task<Result<string>> CheckAssignableAsync(Guid vendorId, DateTime utcNow, CancellationToken cancellationToken = default)
    {
        var vendor = await _vendors.FindByIdAsync(vendorId, cancellationToken);
        if (vendor is null)
        {
            return Result<string>.NotFound(ErrorCodes.VendorNotFound, "That vendor does not exist.");
        }

        // Checked here, in the assignment path, and not only on a dashboard: a lapsed
        // certificate has to stop the work, not just turn a cell red.
        var reason = vendor.CanTakeWork(DateOnly.FromDateTime(utcNow));
        return reason is null
            ? Result<string>.Success(vendor.Name)
            : Result<string>.Invalid(ErrorCodes.VendorNotAssignable, reason, new Dictionary<string, string[]> { ["vendorId"] = new[] { reason } });
    }

    public Task<ServiceLevelTarget?> FindServiceLevelAsync(Guid vendorId, Guid siteId, WorkOrderPriority priority, DateTime utcNow, CancellationToken cancellationToken = default) =>
        _vendors.FindServiceLevelAsync(vendorId, siteId, priority, DateOnly.FromDateTime(utcNow), cancellationToken);
}

/// <summary>
/// Vendors, their contacts, contracts and evaluations.
/// </summary>
/// <remarks>
/// A vendor user can read their own vendor's record and nobody else's. Everything that
/// changes a record needs a staff permission no vendor role holds.
/// </remarks>
public sealed class VendorService : IVendorService
{
    private const int ExpiringSoonDays = 30;

    private readonly IVendorRepository _vendors;
    private readonly IUserRepository _users;
    private readonly ISiteRepository _sites;
    private readonly IVendorAccess _access;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IDateTimeProvider _clock;
    private readonly IAuditLogger _audit;
    private readonly ICurrentUser _currentUser;

    public VendorService(
        IVendorRepository vendors,
        IUserRepository users,
        ISiteRepository sites,
        IVendorAccess access,
        IUnitOfWork unitOfWork,
        IDateTimeProvider clock,
        IAuditLogger audit,
        ICurrentUser currentUser)
    {
        _vendors = vendors;
        _users = users;
        _sites = sites;
        _access = access;
        _unitOfWork = unitOfWork;
        _clock = clock;
        _audit = audit;
        _currentUser = currentUser;
    }

    private DateOnly Today => DateOnly.FromDateTime(_clock.UtcNow);

    // -----------------------------------------------------------------
    // Vendors
    // -----------------------------------------------------------------

    public async Task<Result<PagedResult<VendorSummaryResponse>>> SearchAsync(VendorSearchQuery query, CancellationToken cancellationToken = default)
    {
        var own = await _access.GetCallerVendorIdAsync(cancellationToken);
        return Result<PagedResult<VendorSummaryResponse>>.Success(await _vendors.SearchAsync(query, Today, own, cancellationToken));
    }

    public async Task<Result<VendorDetailResponse>> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var vendor = await FindVisibleAsync(id, cancellationToken);
        return vendor is null ? NotFound() : await DetailAsync(vendor, cancellationToken);
    }

    public async Task<Result<IReadOnlyList<AssignableVendorResponse>>> ListAssignableAsync(CancellationToken cancellationToken = default) =>
        Result<IReadOnlyList<AssignableVendorResponse>>.Success(await _vendors.ListAssignableAsync(Today, cancellationToken));

    public async Task<Result<VendorDetailResponse>> CreateAsync(CreateVendorRequest request, CancellationToken cancellationToken = default)
    {
        var code = request.Code.Trim().ToUpperInvariant();
        if (await _vendors.CodeExistsAsync(code, cancellationToken))
        {
            return Result<VendorDetailResponse>.Conflict(ErrorCodes.VendorCodeAlreadyInUse, $"A vendor with code {code} already exists.");
        }

        // A new vendor starts as prospective: onboarding is a decision, not a default.
        var vendor = new Vendor { Id = Guid.NewGuid(), Code = code, Status = VendorStatus.Prospective };
        Apply(vendor, request);
        _vendors.Add(vendor);

        Audit(AuditEvents.VendorCreated, nameof(Vendor), vendor.Id, new() { ["code"] = code, ["name"] = vendor.Name });
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return await DetailAsync(vendor, cancellationToken);
    }

    public async Task<Result<VendorDetailResponse>> UpdateAsync(Guid id, UpdateVendorRequest request, CancellationToken cancellationToken = default)
    {
        var vendor = await _vendors.FindByIdAsync(id, cancellationToken);
        if (vendor is null)
        {
            return NotFound();
        }

        var previousStatus = vendor.Status;
        Apply(vendor, request);
        vendor.Status = request.Status;

        Audit(AuditEvents.VendorUpdated, nameof(Vendor), vendor.Id, new()
        {
            ["fromStatus"] = previousStatus.ToString(),
            ["toStatus"] = vendor.Status.ToString(),
            ["insuranceExpiresOn"] = vendor.InsuranceExpiresOn?.ToString("yyyy-MM-dd")
        });

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await DetailAsync(vendor, cancellationToken);
    }

    // -----------------------------------------------------------------
    // Contacts
    // -----------------------------------------------------------------

    public async Task<Result<VendorDetailResponse>> AddContactAsync(Guid vendorId, VendorContactRequest request, CancellationToken cancellationToken = default)
    {
        var vendor = await _vendors.FindByIdAsync(vendorId, cancellationToken);
        if (vendor is null)
        {
            return NotFound();
        }

        var linkCheck = await CheckAccountLinkAsync(request.UserId, null, cancellationToken);
        if (linkCheck is not null)
        {
            return linkCheck;
        }

        var contact = new VendorContact { Id = Guid.NewGuid(), VendorId = vendor.Id };
        Apply(contact, request);
        vendor.Contacts.Add(contact);
        _vendors.AddContact(contact);
        KeepOnePrimary(vendor, contact);

        AuditLink(vendor, contact, previousUserId: null);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return await DetailAsync(vendor, cancellationToken);
    }

    public async Task<Result<VendorDetailResponse>> UpdateContactAsync(Guid vendorId, Guid contactId, VendorContactRequest request, CancellationToken cancellationToken = default)
    {
        var vendor = await _vendors.FindByIdAsync(vendorId, cancellationToken);
        var contact = vendor?.Contacts.FirstOrDefault(c => c.Id == contactId);
        if (vendor is null || contact is null)
        {
            return Result<VendorDetailResponse>.NotFound(ErrorCodes.VendorContactNotFound, "That contact does not exist.");
        }

        var linkCheck = await CheckAccountLinkAsync(request.UserId, contact.Id, cancellationToken);
        if (linkCheck is not null)
        {
            return linkCheck;
        }

        var previousUserId = contact.UserId;
        Apply(contact, request);
        KeepOnePrimary(vendor, contact);

        AuditLink(vendor, contact, previousUserId);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return await DetailAsync(vendor, cancellationToken);
    }

    public async Task<Result<VendorDetailResponse>> RemoveContactAsync(Guid vendorId, Guid contactId, CancellationToken cancellationToken = default)
    {
        var vendor = await _vendors.FindByIdAsync(vendorId, cancellationToken);
        var contact = vendor?.Contacts.FirstOrDefault(c => c.Id == contactId);
        if (vendor is null || contact is null)
        {
            return Result<VendorDetailResponse>.NotFound(ErrorCodes.VendorContactNotFound, "That contact does not exist.");
        }

        vendor.Contacts.Remove(contact);
        _vendors.RemoveContact(contact);

        if (contact.UserId is not null)
        {
            Audit(AuditEvents.VendorContactLinked, nameof(VendorContact), contact.Id, new() { ["vendor"] = vendor.Code, ["unlinkedUserId"] = contact.UserId });
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await DetailAsync(vendor, cancellationToken);
    }

    // -----------------------------------------------------------------
    // Contracts
    // -----------------------------------------------------------------

    public async Task<Result<ContractResponse>> CreateContractAsync(Guid vendorId, CreateContractRequest request, CancellationToken cancellationToken = default)
    {
        var vendor = await _vendors.FindByIdAsync(vendorId, cancellationToken);
        if (vendor is null)
        {
            return Result<ContractResponse>.NotFound(ErrorCodes.VendorNotFound, "That vendor does not exist.");
        }

        var reference = request.Reference.Trim();
        if (await _vendors.ContractReferenceExistsAsync(reference, null, cancellationToken))
        {
            return Result<ContractResponse>.Conflict(ErrorCodes.ContractReferenceAlreadyInUse, $"A contract with reference {reference} already exists.");
        }

        var invalid = await ValidateContractAsync(request, cancellationToken);
        if (invalid is not null)
        {
            return invalid;
        }

        var contract = new Contract { Id = Guid.NewGuid(), VendorId = vendor.Id, Vendor = vendor, Reference = reference };
        Apply(contract, request);
        _vendors.AddContract(contract);
        _vendors.ReplaceServiceLevels(contract, request.ServiceLevels);

        Audit(AuditEvents.ContractCreated, nameof(Contract), contract.Id, new()
        {
            ["vendor"] = vendor.Code,
            ["reference"] = reference,
            ["value"] = contract.Value,
            ["endsOn"] = contract.EndsOn.ToString("yyyy-MM-dd")
        });

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return Result<ContractResponse>.Success(await ContractResponseAsync(contract, cancellationToken));
    }

    public async Task<Result<ContractResponse>> UpdateContractAsync(Guid contractId, UpdateContractRequest request, CancellationToken cancellationToken = default)
    {
        var contract = await _vendors.FindContractAsync(contractId, cancellationToken);
        if (contract is null)
        {
            return ContractNotFound();
        }

        if (contract.TerminatedAtUtc is not null)
        {
            return Result<ContractResponse>.Conflict(ErrorCodes.ContractAlreadyTerminated, "A terminated contract cannot be changed.");
        }

        var invalid = await ValidateContractAsync(request, cancellationToken);
        if (invalid is not null)
        {
            return invalid;
        }

        Apply(contract, request);
        _vendors.ReplaceServiceLevels(contract, request.ServiceLevels);

        Audit(AuditEvents.ContractUpdated, nameof(Contract), contract.Id, new()
        {
            ["reference"] = contract.Reference,
            ["value"] = contract.Value,
            ["endsOn"] = contract.EndsOn.ToString("yyyy-MM-dd")
        });

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return Result<ContractResponse>.Success(await ContractResponseAsync(contract, cancellationToken));
    }

    public async Task<Result<ContractResponse>> TerminateContractAsync(Guid contractId, TerminateContractRequest request, CancellationToken cancellationToken = default)
    {
        var contract = await _vendors.FindContractAsync(contractId, cancellationToken);
        if (contract is null)
        {
            return ContractNotFound();
        }

        if (contract.TerminatedAtUtc is not null)
        {
            return Result<ContractResponse>.Conflict(ErrorCodes.ContractAlreadyTerminated, "This contract has already been terminated.");
        }

        contract.TerminatedAtUtc = _clock.UtcNow;
        contract.TerminationReason = request.Reason.Trim();

        Audit(AuditEvents.ContractTerminated, nameof(Contract), contract.Id, new() { ["reference"] = contract.Reference, ["reason"] = contract.TerminationReason });

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return Result<ContractResponse>.Success(await ContractResponseAsync(contract, cancellationToken));
    }

    // -----------------------------------------------------------------
    // Evaluations and performance
    // -----------------------------------------------------------------

    public async Task<Result<VendorEvaluationResponse>> EvaluateAsync(Guid vendorId, CreateVendorEvaluationRequest request, CancellationToken cancellationToken = default)
    {
        var vendor = await _vendors.FindByIdAsync(vendorId, cancellationToken);
        if (vendor is null)
        {
            return Result<VendorEvaluationResponse>.NotFound(ErrorCodes.VendorNotFound, "That vendor does not exist.");
        }

        if (request.PeriodEnd < request.PeriodStart)
        {
            return Result<VendorEvaluationResponse>.Invalid(ErrorCodes.InvalidDateRange, "The period ends before it starts.",
                new Dictionary<string, string[]> { ["periodEnd"] = new[] { "The period ends before it starts." } });
        }

        // The evidence is fixed when the judgement is recorded, so the two always agree.
        var performance = await _vendors.GetPerformanceAsync(vendorId, request.PeriodStart, request.PeriodEnd, cancellationToken);
        var now = _clock.UtcNow;

        var evaluation = new VendorEvaluation
        {
            Id = Guid.NewGuid(),
            VendorId = vendor.Id,
            PeriodStart = request.PeriodStart,
            PeriodEnd = request.PeriodEnd,
            QualityScore = request.QualityScore,
            TimelinessScore = request.TimelinessScore,
            CostScore = request.CostScore,
            SafetyScore = request.SafetyScore,
            Comments = Clean(request.Comments),
            WorkOrdersCompleted = performance.WorkOrdersCompleted,
            WorkOrdersOnTime = performance.WorkOrdersOnTime,
            EvaluatedByUserId = _currentUser.UserId,
            ActorEmail = _currentUser.Email,
            EvaluatedAtUtc = now
        };

        _vendors.AddEvaluation(evaluation);

        Audit(AuditEvents.VendorEvaluated, nameof(Vendor), vendor.Id, new()
        {
            ["overall"] = evaluation.OverallScore,
            ["periodStart"] = evaluation.PeriodStart.ToString("yyyy-MM-dd"),
            ["periodEnd"] = evaluation.PeriodEnd.ToString("yyyy-MM-dd")
        });

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result<VendorEvaluationResponse>.Success(ToResponse(evaluation));
    }

    public async Task<Result<VendorPerformanceResponse>> GetPerformanceAsync(Guid vendorId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken = default)
    {
        var vendor = await FindVisibleAsync(vendorId, cancellationToken);
        if (vendor is null)
        {
            return Result<VendorPerformanceResponse>.NotFound(ErrorCodes.VendorNotFound, "That vendor does not exist.");
        }

        var end = to ?? Today;
        var start = from ?? end.AddDays(-90);
        if (end < start)
        {
            return Result<VendorPerformanceResponse>.Invalid(ErrorCodes.InvalidDateRange, "The period ends before it starts.");
        }

        return Result<VendorPerformanceResponse>.Success(await _vendors.GetPerformanceAsync(vendorId, start, end, cancellationToken));
    }

    // -----------------------------------------------------------------
    // Helpers
    // -----------------------------------------------------------------

    private async Task<Vendor?> FindVisibleAsync(Guid id, CancellationToken cancellationToken)
    {
        var own = await _access.GetCallerVendorIdAsync(cancellationToken);
        if (own is not null && own != id)
        {
            return null;
        }

        return await _vendors.FindByIdAsync(id, cancellationToken);
    }

    private async Task<Result<VendorDetailResponse>?> CheckAccountLinkAsync(Guid? userId, Guid? contactId, CancellationToken cancellationToken)
    {
        if (userId is not { } id)
        {
            return null;
        }

        if (await _users.FindByIdAsync(id, cancellationToken) is null)
        {
            return Result<VendorDetailResponse>.Invalid(ErrorCodes.UserNotFound, "That account does not exist.",
                new Dictionary<string, string[]> { ["userId"] = new[] { "That account does not exist." } });
        }

        if (await _vendors.UserLinkedElsewhereAsync(id, contactId, cancellationToken))
        {
            return Result<VendorDetailResponse>.Conflict(ErrorCodes.AccountLinkedToAnotherVendor,
                "That account is already linked to a vendor contact. One account works for one vendor.");
        }

        return null;
    }

    private async Task<Result<ContractResponse>?> ValidateContractAsync(ContractFieldsRequest request, CancellationToken cancellationToken)
    {
        if (request.EndsOn < request.StartsOn)
        {
            return Result<ContractResponse>.Invalid(ErrorCodes.InvalidDateRange, "The contract ends before it starts.",
                new Dictionary<string, string[]> { ["endsOn"] = new[] { "The contract ends before it starts." } });
        }

        if (request.Value is not null && string.IsNullOrWhiteSpace(request.CurrencyCode))
        {
            return Result<ContractResponse>.Invalid(ErrorCodes.CurrencyRequired, "Give the currency of the contract value.",
                new Dictionary<string, string[]> { ["currencyCode"] = new[] { "Give the currency of the contract value." } });
        }

        if (request.ServiceLevels.GroupBy(s => s.Priority).Any(g => g.Count() > 1))
        {
            return Result<ContractResponse>.Invalid(ErrorCodes.DuplicateServiceLevel, "Give at most one service level per priority.",
                new Dictionary<string, string[]> { ["serviceLevels"] = new[] { "Give at most one service level per priority." } });
        }

        if (request.ServiceLevels.Any(s => s.ResolutionMinutes < s.ResponseMinutes))
        {
            return Result<ContractResponse>.Invalid(ErrorCodes.InvalidRequest, "A resolution target cannot be shorter than the response target.",
                new Dictionary<string, string[]> { ["serviceLevels"] = new[] { "A resolution target cannot be shorter than the response target." } });
        }

        if (request.SiteId is { } siteId && await _sites.FindByIdAsync(siteId, cancellationToken) is null)
        {
            return Result<ContractResponse>.NotFound(ErrorCodes.SiteNotFound, "That site does not exist.");
        }

        return null;
    }

    private static void KeepOnePrimary(Vendor vendor, VendorContact changed)
    {
        if (!changed.IsPrimary)
        {
            return;
        }

        foreach (var other in vendor.Contacts.Where(c => c.Id != changed.Id))
        {
            other.IsPrimary = false;
        }
    }

    private void AuditLink(Vendor vendor, VendorContact contact, Guid? previousUserId)
    {
        if (contact.UserId == previousUserId)
        {
            return;
        }

        // Linking an account is an access-control event: it decides whose work that
        // account can see.
        Audit(AuditEvents.VendorContactLinked, nameof(VendorContact), contact.Id, new()
        {
            ["vendor"] = vendor.Code,
            ["linkedUserId"] = contact.UserId,
            ["unlinkedUserId"] = previousUserId
        });
    }

    private void Audit(string eventType, string entityType, Guid entityId, Dictionary<string, object?> details) =>
        _audit.Write(new AuditEntry
        {
            EventType = eventType,
            UserId = _currentUser.UserId,
            ActorEmail = _currentUser.Email,
            EntityType = entityType,
            EntityId = entityId.ToString(),
            Details = details
        });

    private static void Apply(Vendor vendor, VendorFieldsRequest request)
    {
        vendor.Name = request.Name.Trim();
        vendor.Trade = Clean(request.Trade);
        vendor.Email = Clean(request.Email);
        vendor.Phone = Clean(request.Phone);
        vendor.Website = Clean(request.Website);
        vendor.AddressLine1 = Clean(request.AddressLine1);
        vendor.City = Clean(request.City);
        vendor.Country = Clean(request.Country);
        vendor.TaxNumber = Clean(request.TaxNumber);
        vendor.InsuranceProvider = Clean(request.InsuranceProvider);
        vendor.InsurancePolicyNumber = Clean(request.InsurancePolicyNumber);
        vendor.InsuranceExpiresOn = request.InsuranceExpiresOn;
        vendor.Notes = Clean(request.Notes);
    }

    private static void Apply(VendorContact contact, VendorContactRequest request)
    {
        contact.Name = request.Name.Trim();
        contact.Email = Clean(request.Email);
        contact.Phone = Clean(request.Phone);
        contact.JobTitle = Clean(request.JobTitle);
        contact.IsPrimary = request.IsPrimary;
        contact.UserId = request.UserId;
    }

    private static void Apply(Contract contract, ContractFieldsRequest request)
    {
        contract.Title = request.Title.Trim();
        contract.Scope = Clean(request.Scope);
        contract.SiteId = request.SiteId;
        contract.StartsOn = request.StartsOn;
        contract.EndsOn = request.EndsOn;
        contract.RenewalNoticeDays = request.RenewalNoticeDays;
        contract.Value = request.Value;
        contract.CurrencyCode = Clean(request.CurrencyCode)?.ToUpperInvariant();
    }

    public static InsuranceStanding Standing(DateOnly? expiresOn, DateOnly today) =>
        expiresOn is not { } expires ? InsuranceStanding.Missing
        : expires < today ? InsuranceStanding.Expired
        : expires <= today.AddDays(ExpiringSoonDays) ? InsuranceStanding.ExpiringSoon
        : InsuranceStanding.Valid;

    private async Task<Result<VendorDetailResponse>> DetailAsync(Vendor vendor, CancellationToken cancellationToken)
    {
        var today = Today;
        var reason = vendor.CanTakeWork(today);
        var siteCodes = await SiteCodesAsync(vendor.Contracts.Select(c => c.SiteId), cancellationToken);

        return Result<VendorDetailResponse>.Success(new VendorDetailResponse
        {
            Id = vendor.Id,
            Code = vendor.Code,
            Name = vendor.Name,
            Trade = vendor.Trade,
            Status = vendor.Status,
            Email = vendor.Email,
            Phone = vendor.Phone,
            Website = vendor.Website,
            AddressLine1 = vendor.AddressLine1,
            City = vendor.City,
            Country = vendor.Country,
            TaxNumber = vendor.TaxNumber,
            InsuranceProvider = vendor.InsuranceProvider,
            InsurancePolicyNumber = vendor.InsurancePolicyNumber,
            InsuranceExpiresOn = vendor.InsuranceExpiresOn,
            Insurance = Standing(vendor.InsuranceExpiresOn, today),
            Notes = vendor.Notes,
            CanTakeWork = reason is null,
            CannotTakeWorkReason = reason,
            CreatedAtUtc = vendor.CreatedAtUtc,
            UpdatedAtUtc = vendor.UpdatedAtUtc,
            Contacts = vendor.Contacts
                .OrderByDescending(c => c.IsPrimary).ThenBy(c => c.Name)
                .Select(c => new VendorContactResponse
                {
                    Id = c.Id,
                    Name = c.Name,
                    Email = c.Email,
                    Phone = c.Phone,
                    JobTitle = c.JobTitle,
                    IsPrimary = c.IsPrimary,
                    UserId = c.UserId,
                    UserEmail = c.User?.Email
                })
                .ToList(),
            Contracts = vendor.Contracts
                .OrderByDescending(c => c.EndsOn)
                .Select(c => ToResponse(c, vendor.Name, c.SiteId is { } s ? siteCodes.GetValueOrDefault(s) : null, today))
                .ToList(),
            Evaluations = await _vendors.ListEvaluationsAsync(vendor.Id, cancellationToken)
        });
    }

    private async Task<ContractResponse> ContractResponseAsync(Contract contract, CancellationToken cancellationToken)
    {
        var siteCodes = await SiteCodesAsync(new[] { contract.SiteId }, cancellationToken);
        var vendorName = contract.Vendor?.Name ?? (await _vendors.FindByIdAsync(contract.VendorId, cancellationToken))?.Name ?? string.Empty;
        return ToResponse(contract, vendorName, contract.SiteId is { } s ? siteCodes.GetValueOrDefault(s) : null, Today);
    }

    private async Task<Dictionary<Guid, string>> SiteCodesAsync(IEnumerable<Guid?> siteIds, CancellationToken cancellationToken)
    {
        var ids = siteIds.OfType<Guid>().Distinct().ToList();
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, string>();
        }

        var sites = await _sites.FindByIdsAsync(ids, cancellationToken);
        return sites.ToDictionary(s => s.Id, s => s.Code);
    }

    private static ContractResponse ToResponse(Contract c, string vendorName, string? siteCode, DateOnly today) => new()
    {
        Id = c.Id,
        VendorId = c.VendorId,
        VendorName = vendorName,
        Reference = c.Reference,
        Title = c.Title,
        Scope = c.Scope,
        SiteId = c.SiteId,
        SiteCode = siteCode,
        StartsOn = c.StartsOn,
        EndsOn = c.EndsOn,
        RenewalNoticeDays = c.RenewalNoticeDays,
        Value = c.Value,
        CurrencyCode = c.CurrencyCode,
        Status = c.StatusOn(today),
        RenewalDue = c.RenewalDue(today),
        TerminatedAtUtc = c.TerminatedAtUtc,
        TerminationReason = c.TerminationReason,
        ServiceLevels = c.ServiceLevels
            .OrderBy(s => s.Priority)
            .Select(s => new ServiceLevelResponse { Priority = s.Priority, ResponseMinutes = s.ResponseMinutes, ResolutionMinutes = s.ResolutionMinutes })
            .ToList()
    };

    private static VendorEvaluationResponse ToResponse(VendorEvaluation e) => new()
    {
        Id = e.Id,
        PeriodStart = e.PeriodStart,
        PeriodEnd = e.PeriodEnd,
        QualityScore = e.QualityScore,
        TimelinessScore = e.TimelinessScore,
        CostScore = e.CostScore,
        SafetyScore = e.SafetyScore,
        OverallScore = e.OverallScore,
        Comments = e.Comments,
        WorkOrdersCompleted = e.WorkOrdersCompleted,
        WorkOrdersOnTime = e.WorkOrdersOnTime,
        ActorEmail = e.ActorEmail,
        EvaluatedAtUtc = e.EvaluatedAtUtc
    };

    private static Result<VendorDetailResponse> NotFound() =>
        Result<VendorDetailResponse>.NotFound(ErrorCodes.VendorNotFound, "That vendor does not exist.");

    private static Result<ContractResponse> ContractNotFound() =>
        Result<ContractResponse>.NotFound(ErrorCodes.ContractNotFound, "That contract does not exist.");

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
