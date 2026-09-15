using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Vendors;
using InfraSphere.Application.Services;
using InfraSphere.Domain.Entities;
using InfraSphere.Domain.Enums;

namespace InfraSphere.UnitTests.Fakes;

/// <summary>In-memory vendors, reading work orders from the shared maintenance store.</summary>
public sealed class FakeVendorRepository : IVendorRepository
{
    private readonly List<Vendor> _vendors;
    private readonly List<VendorEvaluation> _evaluations;
    private readonly FakeMaintenanceStore _maintenance;

    public FakeVendorRepository(List<Vendor> vendors, List<VendorEvaluation> evaluations, FakeMaintenanceStore maintenance)
    {
        _vendors = vendors;
        _evaluations = evaluations;
        _maintenance = maintenance;
    }

    private IEnumerable<VendorContact> Contacts => _vendors.SelectMany(v => v.Contacts);

    private IEnumerable<Contract> Contracts => _vendors.SelectMany(v => v.Contracts);

    public Task<Vendor?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_vendors.FirstOrDefault(v => v.Id == id));

    public Task<IReadOnlyList<VendorEvaluationResponse>> ListEvaluationsAsync(Guid vendorId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<VendorEvaluationResponse>>(_evaluations
            .Where(e => e.VendorId == vendorId)
            .Select(e => new VendorEvaluationResponse { Id = e.Id, OverallScore = e.OverallScore, WorkOrdersCompleted = e.WorkOrdersCompleted })
            .ToList());

    public Task<PagedResult<VendorSummaryResponse>> SearchAsync(VendorSearchQuery query, DateOnly today, Guid? restrictToVendorId, CancellationToken cancellationToken = default)
    {
        var all = _vendors
            .Where(v => restrictToVendorId is null || v.Id == restrictToVendorId)
            .Where(v => query.InsuranceExpiringWithinDays is not { } days || v.InsuranceExpiresOn is null || v.InsuranceExpiresOn <= today.AddDays(days))
            .OrderBy(v => v.Name)
            .Select(v => new VendorSummaryResponse
            {
                Id = v.Id,
                Code = v.Code,
                Name = v.Name,
                Status = v.Status,
                InsuranceExpiresOn = v.InsuranceExpiresOn,
                Insurance = VendorService.Standing(v.InsuranceExpiresOn, today)
            })
            .ToList();

        return Task.FromResult(new PagedResult<VendorSummaryResponse>(all, all.Count, 1, Math.Max(all.Count, 1)));
    }

    public Task<bool> CodeExistsAsync(string code, CancellationToken cancellationToken = default) =>
        Task.FromResult(_vendors.Any(v => v.Code == code));

    public Task<bool> ContractReferenceExistsAsync(string reference, Guid? excludingContractId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Contracts.Any(c => c.Reference == reference && c.Id != excludingContractId));

    public Task<Guid?> FindVendorIdForUserAsync(Guid userId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Contacts.FirstOrDefault(c => c.UserId == userId)?.VendorId);

    public Task<bool> UserLinkedElsewhereAsync(Guid userId, Guid? excludingContactId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Contacts.Any(c => c.UserId == userId && c.Id != excludingContactId));

    public Task<Contract?> FindContractAsync(Guid contractId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Contracts.FirstOrDefault(c => c.Id == contractId));

    public Task<IReadOnlyList<AssignableVendorResponse>> ListAssignableAsync(DateOnly today, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<AssignableVendorResponse>>(_vendors
            .Where(v => v.CanTakeWork(today) is null)
            .Select(v => new AssignableVendorResponse { Id = v.Id, Code = v.Code, Name = v.Name })
            .ToList());

    public Task<ServiceLevelTarget?> FindServiceLevelAsync(Guid vendorId, Guid siteId, WorkOrderPriority priority, DateOnly today, CancellationToken cancellationToken = default)
    {
        var match = Contracts
            .Where(c => c.VendorId == vendorId && c.StatusOn(today) == ContractStatus.Active && c.CoversSite(siteId))
            .OrderBy(c => c.SiteId is null ? 1 : 0)
            .SelectMany(c => c.ServiceLevels.Where(s => s.Priority == priority).Select(s => new ServiceLevelTarget(c.Reference, s.ResponseMinutes, s.ResolutionMinutes)))
            .FirstOrDefault();

        return Task.FromResult(match);
    }

    public Task<VendorPerformanceResponse> GetPerformanceAsync(Guid vendorId, DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        var start = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var end = to.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var completed = _maintenance.WorkOrders
            .Where(w => w.AssignedVendorId == vendorId && w.CompletedAtUtc >= start && w.CompletedAtUtc < end)
            .ToList();

        return Task.FromResult(new VendorPerformanceResponse
        {
            From = from,
            To = to,
            WorkOrdersCompleted = completed.Count,
            WorkOrdersOnTime = completed.Count(w => w.DueAtUtc is null || w.CompletedAtUtc <= w.DueAtUtc)
        });
    }

    public void Add(Vendor vendor) => _vendors.Add(vendor);

    public void AddContact(VendorContact contact)
    {
        // The service adds the contact to the vendor's collection itself.
    }

    public void RemoveContact(VendorContact contact)
    {
    }

    public void AddContract(Contract contract) => _vendors.First(v => v.Id == contract.VendorId).Contracts.Add(contract);

    public void ReplaceServiceLevels(Contract contract, IReadOnlyList<ServiceLevelRequest> serviceLevels)
    {
        contract.ServiceLevels.Clear();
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

    public void AddEvaluation(VendorEvaluation evaluation) => _evaluations.Add(evaluation);
}
