using InfraSphere.Api.Authorization;
using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Vendors;
using InfraSphere.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace InfraSphere.Api.Controllers;

/// <summary>
/// Vendors, their contacts, contracts and evaluations.
/// </summary>
/// <remarks>
/// A vendor user reads their own vendor only; every write needs a staff permission.
/// </remarks>
[Authorize]
public sealed class VendorsController : ApiControllerBase
{
    private readonly IVendorService _vendors;

    public VendorsController(IVendorService vendors) => _vendors = vendors;

    [HttpGet]
    [RequiresPermission(Permissions.Vendors.Read)]
    [ProducesResponseType(typeof(PagedResult<VendorSummaryResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Search([FromQuery] VendorSearchQuery query, CancellationToken cancellationToken)
        => ToActionResult(await _vendors.SearchAsync(query, cancellationToken));

    /// <summary>
    /// Vendors that may be given work today. Under <c>maintenance.assign</c>, not
    /// <c>vendors.read</c>: it backs the assignment picker, for people who dispatch work.
    /// </summary>
    [HttpGet("assignable")]
    [RequiresPermission(Permissions.Maintenance.Assign)]
    [ProducesResponseType(typeof(IReadOnlyList<AssignableVendorResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ListAssignable(CancellationToken cancellationToken)
        => ToActionResult(await _vendors.ListAssignableAsync(cancellationToken));

    [HttpGet("{id:guid}")]
    [RequiresPermission(Permissions.Vendors.Read)]
    [ProducesResponseType(typeof(VendorDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
        => ToActionResult(await _vendors.GetByIdAsync(id, cancellationToken));

    /// <summary>Onboards a vendor, as Prospective.</summary>
    [HttpPost]
    [RequiresPermission(Permissions.Vendors.Create)]
    [ProducesResponseType(typeof(VendorDetailResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create([FromBody] CreateVendorRequest request, CancellationToken cancellationToken)
    {
        var result = await _vendors.CreateAsync(request, cancellationToken);
        return ToCreatedResult(result, nameof(GetById), new { id = result.Value?.Id });
    }

    [HttpPut("{id:guid}")]
    [RequiresPermission(Permissions.Vendors.Update)]
    [ProducesResponseType(typeof(VendorDetailResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateVendorRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _vendors.UpdateAsync(id, request, cancellationToken));

    /// <summary>Adds a person. <c>userId</c> links their account, scoping it to this vendor's work.</summary>
    [HttpPost("{id:guid}/contacts")]
    [RequiresPermission(Permissions.Vendors.Update)]
    [ProducesResponseType(typeof(VendorDetailResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> AddContact(Guid id, [FromBody] VendorContactRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _vendors.AddContactAsync(id, request, cancellationToken));

    [HttpPut("{id:guid}/contacts/{contactId:guid}")]
    [RequiresPermission(Permissions.Vendors.Update)]
    [ProducesResponseType(typeof(VendorDetailResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateContact(Guid id, Guid contactId, [FromBody] VendorContactRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _vendors.UpdateContactAsync(id, contactId, request, cancellationToken));

    [HttpDelete("{id:guid}/contacts/{contactId:guid}")]
    [RequiresPermission(Permissions.Vendors.Update)]
    [ProducesResponseType(typeof(VendorDetailResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> RemoveContact(Guid id, Guid contactId, CancellationToken cancellationToken)
        => ToActionResult(await _vendors.RemoveContactAsync(id, contactId, cancellationToken));

    [HttpPost("{id:guid}/contracts")]
    [RequiresPermission(Permissions.Vendors.ManageContracts)]
    [ProducesResponseType(typeof(ContractResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateContract(Guid id, [FromBody] CreateContractRequest request, CancellationToken cancellationToken)
    {
        var result = await _vendors.CreateContractAsync(id, request, cancellationToken);
        return ToCreatedResult(result, nameof(GetById), new { id });
    }

    /// <summary>Everything but the reference. Replaces the service levels.</summary>
    [HttpPut("contracts/{contractId:guid}")]
    [RequiresPermission(Permissions.Vendors.ManageContracts)]
    [ProducesResponseType(typeof(ContractResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateContract(Guid contractId, [FromBody] UpdateContractRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _vendors.UpdateContractAsync(contractId, request, cancellationToken));

    [HttpPost("contracts/{contractId:guid}/terminate")]
    [RequiresPermission(Permissions.Vendors.ManageContracts)]
    [ProducesResponseType(typeof(ContractResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> TerminateContract(Guid contractId, [FromBody] TerminateContractRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _vendors.TerminateContractAsync(contractId, request, cancellationToken));

    /// <summary>Scores the vendor for a period; the work-order figures are computed and stored alongside.</summary>
    [HttpPost("{id:guid}/evaluations")]
    [RequiresPermission(Permissions.Vendors.Evaluate)]
    [ProducesResponseType(typeof(VendorEvaluationResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> Evaluate(Guid id, [FromBody] CreateVendorEvaluationRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _vendors.EvaluateAsync(id, request, cancellationToken));

    /// <summary>Maintenance figures for the period. Defaults to the last 90 days.</summary>
    [HttpGet("{id:guid}/performance")]
    [RequiresPermission(Permissions.Vendors.Read)]
    [ProducesResponseType(typeof(VendorPerformanceResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPerformance(Guid id, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken cancellationToken)
        => ToActionResult(await _vendors.GetPerformanceAsync(id, from, to, cancellationToken));
}
