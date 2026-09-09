using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Vendors;
using InfraSphere.Domain.Entities;

namespace InfraSphere.Application.Abstractions;

public interface IVendorRepository
{
    /// <summary>Tracked, with contacts (and their accounts) and contracts (with service levels).</summary>
    Task<Vendor?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<VendorEvaluationResponse>> ListEvaluationsAsync(Guid vendorId, CancellationToken cancellationToken = default);

    /// <param name="restrictToVendorId">Set for a vendor user: only their own company.</param>
    Task<PagedResult<VendorSummaryResponse>> SearchAsync(VendorSearchQuery query, DateOnly today, Guid? restrictToVendorId, CancellationToken cancellationToken = default);

    Task<bool> CodeExistsAsync(string code, CancellationToken cancellationToken = default);

    Task<bool> ContractReferenceExistsAsync(string reference, Guid? excludingContractId, CancellationToken cancellationToken = default);

    /// <summary>The vendor contact an account is linked to, if any.</summary>
    Task<Guid?> FindVendorIdForUserAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<bool> UserLinkedElsewhereAsync(Guid userId, Guid? excludingContactId, CancellationToken cancellationToken = default);

    /// <summary>Tracked, with service levels.</summary>
    Task<Contract?> FindContractAsync(Guid contractId, CancellationToken cancellationToken = default);

    /// <summary>Active vendors with insurance in date: who may be given work today.</summary>
    Task<IReadOnlyList<AssignableVendorResponse>> ListAssignableAsync(DateOnly today, CancellationToken cancellationToken = default);

    /// <summary>
    /// The service level for a priority under the vendor's contract active today that
    /// covers the site. A site-specific contract wins over an estate-wide one.
    /// </summary>
    Task<ServiceLevelTarget?> FindServiceLevelAsync(Guid vendorId, Guid siteId, Domain.Enums.WorkOrderPriority priority, DateOnly today, CancellationToken cancellationToken = default);

    /// <summary>Maintenance figures for work assigned to the vendor between the two instants.</summary>
    Task<VendorPerformanceResponse> GetPerformanceAsync(Guid vendorId, DateOnly from, DateOnly to, CancellationToken cancellationToken = default);

    void Add(Vendor vendor);

    void AddContact(VendorContact contact);

    void RemoveContact(VendorContact contact);

    void AddContract(Contract contract);

    void ReplaceServiceLevels(Contract contract, IReadOnlyList<ServiceLevelRequest> serviceLevels);

    void AddEvaluation(VendorEvaluation evaluation);
}
