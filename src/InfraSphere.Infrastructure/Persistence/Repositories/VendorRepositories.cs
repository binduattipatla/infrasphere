using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Vendors;
using InfraSphere.Application.Services;
using InfraSphere.Domain.Entities;
using InfraSphere.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace InfraSphere.Infrastructure.Persistence.Repositories;

public sealed class VendorRepository : IVendorRepository
{
    private static readonly WorkOrderStatus[] OpenStatuses =
    {
        WorkOrderStatus.Approved,
        WorkOrderStatus.Assigned,
        WorkOrderStatus.InProgress,
        WorkOrderStatus.OnHold
    };

    private readonly InfraSphereDbContext _db;

    public VendorRepository(InfraSphereDbContext db) => _db = db;

    public Task<Vendor?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        _db.Vendors
            .Include(v => v.Contacts).ThenInclude(c => c.User)
            .Include(v => v.Contracts).ThenInclude(c => c.ServiceLevels)
            .AsSplitQuery()
            .FirstOrDefaultAsync(v => v.Id == id, cancellationToken);

    public async Task<IReadOnlyList<VendorEvaluationResponse>> ListEvaluationsAsync(Guid vendorId, CancellationToken cancellationToken = default)
    {
        var rows = await _db.VendorEvaluations
            .AsNoTracking()
            .Where(e => e.VendorId == vendorId)
            .OrderByDescending(e => e.PeriodEnd).ThenByDescending(e => e.EvaluatedAtUtc)
            .ToListAsync(cancellationToken);

        return rows.Select(e => new VendorEvaluationResponse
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
        }).ToList();
    }

    public async Task<PagedResult<VendorSummaryResponse>> SearchAsync(VendorSearchQuery query, DateOnly today, Guid? restrictToVendorId, CancellationToken cancellationToken = default)
    {
        var page = query.Page < 1 ? 1 : query.Page;
        var pageSize = query.PageSize is < 1 or > 200 ? 25 : query.PageSize;

        IQueryable<Vendor> source = _db.Vendors.AsNoTracking();

        if (restrictToVendorId is { } own) source = source.Where(v => v.Id == own);
        if (query.Status is { } status) source = source.Where(v => v.Status == status);
        if (!string.IsNullOrWhiteSpace(query.Trade)) source = source.Where(v => v.Trade == query.Trade.Trim());

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = $"%{query.Search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
            source = source.Where(v =>
                EF.Functions.ILike(v.Code, term, "\\") ||
                EF.Functions.ILike(v.Name, term, "\\") ||
                (v.Trade != null && EF.Functions.ILike(v.Trade, term, "\\")));
        }

        if (query.InsuranceExpiringWithinDays is { } days)
        {
            // Lapsed, missing, or about to lapse: everything that needs chasing.
            var cutoff = today.AddDays(days);
            source = source.Where(v => v.InsuranceExpiresOn == null || v.InsuranceExpiresOn <= cutoff);
        }

        var totalCount = await source.CountAsync(cancellationToken);
        if (totalCount == 0)
        {
            return PagedResult<VendorSummaryResponse>.Empty(page, pageSize);
        }

        IOrderedQueryable<Vendor> ordered = (query.SortBy?.ToLowerInvariant()) switch
        {
            "code" => query.SortDescending ? source.OrderByDescending(v => v.Code) : source.OrderBy(v => v.Code),
            "insuranceexpireson" => query.SortDescending ? source.OrderByDescending(v => v.InsuranceExpiresOn) : source.OrderBy(v => v.InsuranceExpiresOn),
            _ => query.SortDescending ? source.OrderByDescending(v => v.Name) : source.OrderBy(v => v.Name)
        };

        var rows = await ordered.ThenBy(v => v.Code)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(v => new
            {
                v.Id,
                v.Code,
                v.Name,
                v.Trade,
                v.Status,
                v.Email,
                v.Phone,
                v.InsuranceExpiresOn,
                ActiveContracts = v.Contracts.Count(c => c.TerminatedAtUtc == null && c.StartsOn <= today && c.EndsOn >= today),
                OpenWorkOrders = _db.WorkOrders.Count(w => w.AssignedVendorId == v.Id && OpenStatuses.Contains(w.Status)),
                Latest = v.Evaluations.OrderByDescending(e => e.PeriodEnd).ThenByDescending(e => e.EvaluatedAtUtc)
                    .Select(e => new { e.QualityScore, e.TimelinessScore, e.CostScore, e.SafetyScore })
                    .FirstOrDefault()
            })
            .ToListAsync(cancellationToken);

        var items = rows.Select(v => new VendorSummaryResponse
        {
            Id = v.Id,
            Code = v.Code,
            Name = v.Name,
            Trade = v.Trade,
            Status = v.Status,
            Email = v.Email,
            Phone = v.Phone,
            InsuranceExpiresOn = v.InsuranceExpiresOn,
            Insurance = VendorService.Standing(v.InsuranceExpiresOn, today),
            ActiveContracts = v.ActiveContracts,
            OpenWorkOrders = v.OpenWorkOrders,
            LatestOverallScore = v.Latest is null
                ? null
                : Math.Round((v.Latest.QualityScore + v.Latest.TimelinessScore + v.Latest.CostScore + v.Latest.SafetyScore) / 4m, 2)
        }).ToList();

        return new PagedResult<VendorSummaryResponse>(items, totalCount, page, pageSize);
    }

    public Task<bool> CodeExistsAsync(string code, CancellationToken cancellationToken = default) =>
        _db.Vendors.AnyAsync(v => v.Code == code, cancellationToken);

    public Task<bool> ContractReferenceExistsAsync(string reference, Guid? excludingContractId, CancellationToken cancellationToken = default) =>
        _db.Contracts.AnyAsync(c => c.Reference == reference && (excludingContractId == null || c.Id != excludingContractId.Value), cancellationToken);

    public Task<Guid?> FindVendorIdForUserAsync(Guid userId, CancellationToken cancellationToken = default) =>
        _db.VendorContacts.AsNoTracking()
            .Where(c => c.UserId == userId)
            .Select(c => (Guid?)c.VendorId)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<bool> UserLinkedElsewhereAsync(Guid userId, Guid? excludingContactId, CancellationToken cancellationToken = default) =>
        _db.VendorContacts.AnyAsync(c => c.UserId == userId && (excludingContactId == null || c.Id != excludingContactId.Value), cancellationToken);

    public Task<Contract?> FindContractAsync(Guid contractId, CancellationToken cancellationToken = default) =>
        _db.Contracts.Include(c => c.ServiceLevels).Include(c => c.Vendor).FirstOrDefaultAsync(c => c.Id == contractId, cancellationToken);

    public async Task<IReadOnlyList<AssignableVendorResponse>> ListAssignableAsync(DateOnly today, CancellationToken cancellationToken = default) =>
        await _db.Vendors.AsNoTracking()
            .Where(v => v.Status == VendorStatus.Active && v.InsuranceExpiresOn != null && v.InsuranceExpiresOn >= today)
            .OrderBy(v => v.Name)
            .Select(v => new AssignableVendorResponse { Id = v.Id, Code = v.Code, Name = v.Name, Trade = v.Trade })
            .ToListAsync(cancellationToken);

    public async Task<ServiceLevelTarget?> FindServiceLevelAsync(Guid vendorId, Guid siteId, WorkOrderPriority priority, DateOnly today, CancellationToken cancellationToken = default)
    {
        var match = await _db.ServiceLevelAgreements.AsNoTracking()
            .Where(s => s.Priority == priority &&
                        s.Contract.VendorId == vendorId &&
                        s.Contract.TerminatedAtUtc == null &&
                        s.Contract.StartsOn <= today && s.Contract.EndsOn >= today &&
                        (s.Contract.SiteId == null || s.Contract.SiteId == siteId))
            // A contract for this site is more specific than an estate-wide one.
            .OrderBy(s => s.Contract.SiteId == null ? 1 : 0)
            .ThenBy(s => s.ResolutionMinutes)
            .Select(s => new { s.Contract.Reference, s.ResponseMinutes, s.ResolutionMinutes })
            .FirstOrDefaultAsync(cancellationToken);

        return match is null ? null : new ServiceLevelTarget(match.Reference, match.ResponseMinutes, match.ResolutionMinutes);
    }

    public async Task<VendorPerformanceResponse> GetPerformanceAsync(Guid vendorId, DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        var start = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var end = to.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

        var jobs = await _db.WorkOrders.AsNoTracking()
            .Where(w => w.AssignedVendorId == vendorId &&
                        ((w.AssignedAtUtc >= start && w.AssignedAtUtc < end) ||
                         (w.CompletedAtUtc >= start && w.CompletedAtUtc < end)))
            .Select(w => new { w.AssignedAtUtc, w.StartedAtUtc, w.CompletedAtUtc, w.DueAtUtc })
            .ToListAsync(cancellationToken);

        var open = await _db.WorkOrders.CountAsync(w => w.AssignedVendorId == vendorId && OpenStatuses.Contains(w.Status), cancellationToken);

        var assigned = jobs.Count(j => j.AssignedAtUtc >= start && j.AssignedAtUtc < end);
        var completed = jobs.Where(j => j.CompletedAtUtc >= start && j.CompletedAtUtc < end).ToList();
        var onTime = completed.Count(j => j.DueAtUtc is null || j.CompletedAtUtc <= j.DueAtUtc);

        var responses = jobs.Where(j => j.AssignedAtUtc is not null && j.StartedAtUtc is not null)
            .Select(j => (j.StartedAtUtc!.Value - j.AssignedAtUtc!.Value).TotalMinutes).ToList();
        var resolutions = completed.Where(j => j.AssignedAtUtc is not null)
            .Select(j => (j.CompletedAtUtc!.Value - j.AssignedAtUtc!.Value).TotalMinutes).ToList();

        return new VendorPerformanceResponse
        {
            From = from,
            To = to,
            WorkOrdersAssigned = assigned,
            WorkOrdersCompleted = completed.Count,
            WorkOrdersOnTime = onTime,
            OnTimePercent = completed.Count == 0 ? null : Math.Round(100m * onTime / completed.Count, 1),
            AverageResponseMinutes = responses.Count == 0 ? null : (int)Math.Round(responses.Average()),
            AverageResolutionMinutes = resolutions.Count == 0 ? null : (int)Math.Round(resolutions.Average()),
            OpenWorkOrders = open
        };
    }

    public void Add(Vendor vendor) => _db.Vendors.Add(vendor);

    public void AddContact(VendorContact contact) => _db.VendorContacts.Add(contact);

    public void RemoveContact(VendorContact contact) => _db.VendorContacts.Remove(contact);

    public void AddContract(Contract contract) => _db.Contracts.Add(contract);

    public void ReplaceServiceLevels(Contract contract, IReadOnlyList<ServiceLevelRequest> serviceLevels)
    {
        foreach (var existing in contract.ServiceLevels.ToList())
        {
            contract.ServiceLevels.Remove(existing);
            _db.ServiceLevelAgreements.Remove(existing);
        }

        foreach (var level in serviceLevels)
        {
            contract.ServiceLevels.Add(new ServiceLevelAgreement
            {
                Id = Guid.NewGuid(),
                ContractId = contract.Id,
                Priority = level.Priority,
                ResponseMinutes = level.ResponseMinutes,
                ResolutionMinutes = level.ResolutionMinutes
            });
        }
    }

    public void AddEvaluation(VendorEvaluation evaluation) => _db.VendorEvaluations.Add(evaluation);
}
