using InfraSphere.Api.Authorization;
using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Compliance;
using InfraSphere.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace InfraSphere.Api.Controllers;

/// <summary>Compliance obligations, their evidence, and the platform audit trail.</summary>
[Authorize]
public sealed class ComplianceController : ApiControllerBase
{
    private readonly IComplianceService _compliance;

    public ComplianceController(IComplianceService compliance) => _compliance = compliance;

    [HttpGet("obligations")]
    [RequiresPermission(Permissions.Compliance.Read)]
    [ProducesResponseType(typeof(PagedResult<ObligationSummaryResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Search([FromQuery] ObligationSearchQuery query, CancellationToken cancellationToken)
        => ToActionResult(await _compliance.SearchAsync(query, cancellationToken));

    /// <summary>Counts by status — overall, per site and per regime — within the caller's scope.</summary>
    [HttpGet("summary")]
    [RequiresPermission(Permissions.Compliance.Read)]
    [ProducesResponseType(typeof(ComplianceSummaryResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> Summary(CancellationToken cancellationToken)
        => ToActionResult(await _compliance.SummariseAsync(cancellationToken));

    [HttpGet("obligations/{id:guid}")]
    [RequiresPermission(Permissions.Compliance.Read)]
    [ProducesResponseType(typeof(ObligationDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
        => ToActionResult(await _compliance.GetByIdAsync(id, cancellationToken));

    [HttpPost("obligations")]
    [RequiresPermission(Permissions.Compliance.Manage)]
    [ProducesResponseType(typeof(ObligationDetailResponse), StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] CreateObligationRequest request, CancellationToken cancellationToken)
    {
        var result = await _compliance.CreateAsync(request, cancellationToken);
        return ToCreatedResult(result, nameof(GetById), new { id = result.Value?.Id });
    }

    [HttpPut("obligations/{id:guid}")]
    [RequiresPermission(Permissions.Compliance.Manage)]
    [ProducesResponseType(typeof(ObligationDetailResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateObligationRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _compliance.UpdateAsync(id, request, cancellationToken));

    /// <summary>Records a check and its evidence. A fail can raise a corrective work order (needs <c>maintenance.create</c>).</summary>
    [HttpPost("obligations/{id:guid}/attestations")]
    [RequiresPermission(Permissions.Compliance.Attest)]
    [ProducesResponseType(typeof(ObligationDetailResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> Attest(Guid id, [FromBody] RecordAttestationRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _compliance.AttestAsync(id, request, cancellationToken));

    /// <summary>The platform audit trail, newest first. Under <c>audit.read</c>, not compliance: it is a security record.</summary>
    [HttpGet("audit-trail")]
    [RequiresPermission(Permissions.Audit.Read)]
    [ProducesResponseType(typeof(PagedResult<AuditLogResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> AuditTrail([FromQuery] AuditSearchQuery query, CancellationToken cancellationToken)
        => ToActionResult(await _compliance.SearchAuditTrailAsync(query, cancellationToken));
}
