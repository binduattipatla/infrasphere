using InfraSphere.Api.Authorization;
using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Helpdesk;
using InfraSphere.Application.DTOs.Maintenance;
using InfraSphere.Domain.Constants;
using InfraSphere.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace InfraSphere.Api.Controllers;

/// <summary>
/// Service requests, and the categories and SLA policies behind them.
/// </summary>
/// <remarks>
/// Moves a requester makes on their own ticket — comment, close, reopen, cancel, rate —
/// need only <c>helpdesk.read</c>: the service checks that the ticket is theirs. Moves
/// that work a ticket name the helpdesk permission they need.
/// </remarks>
[Authorize]
public sealed class HelpdeskController : ApiControllerBase
{
    private readonly IServiceRequestService _requests;
    private readonly IHelpdeskConfigurationService _configuration;

    public HelpdeskController(IServiceRequestService requests, IHelpdeskConfigurationService configuration)
    {
        _requests = requests;
        _configuration = configuration;
    }

    // -----------------------------------------------------------------
    // Requests
    // -----------------------------------------------------------------

    /// <summary>The helpdesk's queue, or — for a requester — their own tickets.</summary>
    [HttpGet("requests")]
    [RequiresPermission(Permissions.Helpdesk.Read)]
    [ProducesResponseType(typeof(PagedResult<ServiceRequestSummaryResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Search([FromQuery] ServiceRequestSearchQuery query, CancellationToken cancellationToken)
        => ToActionResult(await _requests.SearchAsync(query, cancellationToken));

    [HttpGet("requests/{id:guid}")]
    [RequiresPermission(Permissions.Helpdesk.Read)]
    [ProducesResponseType(typeof(ServiceRequestDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
        => ToActionResult(await _requests.GetByIdAsync(id, cancellationToken));

    [HttpPost("requests")]
    [RequiresPermission(Permissions.Helpdesk.Create)]
    [ProducesResponseType(typeof(ServiceRequestDetailResponse), StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] CreateServiceRequestRequest request, CancellationToken cancellationToken)
    {
        var result = await _requests.CreateAsync(request, cancellationToken);
        return ToCreatedResult(result, nameof(GetById), new { id = result.Value?.Id });
    }

    [HttpPost("requests/{id:guid}/assign")]
    [RequiresPermission(Permissions.Helpdesk.Assign)]
    public Task<IActionResult> Assign(Guid id, [FromBody] ServiceRequestActionRequest request, CancellationToken cancellationToken)
        => Act(id, ServiceRequestAction.Assign, request, cancellationToken);

    [HttpPost("requests/{id:guid}/start")]
    [RequiresPermission(Permissions.Helpdesk.Resolve)]
    public Task<IActionResult> Start(Guid id, [FromBody] ServiceRequestActionRequest request, CancellationToken cancellationToken)
        => Act(id, ServiceRequestAction.Start, request, cancellationToken);

    /// <summary>Waiting on the requester. Pauses the SLA clock; their next comment restarts it.</summary>
    [HttpPost("requests/{id:guid}/await-requester")]
    [RequiresPermission(Permissions.Helpdesk.Resolve)]
    public Task<IActionResult> AwaitRequester(Guid id, [FromBody] ServiceRequestActionRequest request, CancellationToken cancellationToken)
        => Act(id, ServiceRequestAction.AwaitRequester, request, cancellationToken);

    /// <summary>Waiting on parts or a third party. Pauses the SLA clock.</summary>
    [HttpPost("requests/{id:guid}/await-parts")]
    [RequiresPermission(Permissions.Helpdesk.Resolve)]
    public Task<IActionResult> AwaitParts(Guid id, [FromBody] ServiceRequestActionRequest request, CancellationToken cancellationToken)
        => Act(id, ServiceRequestAction.AwaitParts, request, cancellationToken);

    [HttpPost("requests/{id:guid}/resume")]
    [RequiresPermission(Permissions.Helpdesk.Resolve)]
    public Task<IActionResult> Resume(Guid id, [FromBody] ServiceRequestActionRequest request, CancellationToken cancellationToken)
        => Act(id, ServiceRequestAction.Resume, request, cancellationToken);

    [HttpPost("requests/{id:guid}/resolve")]
    [RequiresPermission(Permissions.Helpdesk.Resolve)]
    public Task<IActionResult> Resolve(Guid id, [FromBody] ServiceRequestActionRequest request, CancellationToken cancellationToken)
        => Act(id, ServiceRequestAction.Resolve, request, cancellationToken);

    /// <summary>The requester, or the helpdesk, says it is not fixed after all.</summary>
    [HttpPost("requests/{id:guid}/reopen")]
    [RequiresPermission(Permissions.Helpdesk.Read)]
    public Task<IActionResult> Reopen(Guid id, [FromBody] ServiceRequestActionRequest request, CancellationToken cancellationToken)
        => Act(id, ServiceRequestAction.Reopen, request, cancellationToken);

    [HttpPost("requests/{id:guid}/close")]
    [RequiresPermission(Permissions.Helpdesk.Read)]
    public Task<IActionResult> Close(Guid id, [FromBody] ServiceRequestActionRequest request, CancellationToken cancellationToken)
        => Act(id, ServiceRequestAction.Close, request, cancellationToken);

    /// <summary>The requester before work starts, or the helpdesk at any point.</summary>
    [HttpPost("requests/{id:guid}/cancel")]
    [RequiresPermission(Permissions.Helpdesk.Read)]
    public Task<IActionResult> Cancel(Guid id, [FromBody] ServiceRequestActionRequest request, CancellationToken cancellationToken)
        => Act(id, ServiceRequestAction.Cancel, request, cancellationToken);

    [HttpPost("requests/{id:guid}/comments")]
    [RequiresPermission(Permissions.Helpdesk.Read)]
    [ProducesResponseType(typeof(ServiceRequestDetailResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> Comment(Guid id, [FromBody] AddRequestCommentRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _requests.AddCommentAsync(id, request, cancellationToken));

    [HttpPost("requests/{id:guid}/rating")]
    [RequiresPermission(Permissions.Helpdesk.Read)]
    [ProducesResponseType(typeof(ServiceRequestDetailResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> Rate(Guid id, [FromBody] RateServiceRequestRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _requests.RateAsync(id, request, cancellationToken));

    /// <summary>Raises a work order from the ticket. Needs <c>maintenance.create</c> as well.</summary>
    [HttpPost("requests/{id:guid}/escalate")]
    [RequiresPermission(Permissions.Helpdesk.Assign)]
    [ProducesResponseType(typeof(ServiceRequestDetailResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> Escalate(Guid id, [FromBody] EscalateServiceRequestRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _requests.EscalateAsync(id, request, cancellationToken));

    // -----------------------------------------------------------------
    // Pickers
    // -----------------------------------------------------------------

    /// <summary>Every active site, for raising a ticket. Not scoped: anyone may report a problem anywhere.</summary>
    [HttpGet("sites")]
    [RequiresPermission(Permissions.Helpdesk.Create)]
    [ProducesResponseType(typeof(IReadOnlyList<HelpdeskSiteResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ListSites(CancellationToken cancellationToken)
        => ToActionResult(await _requests.ListSitesAsync(cancellationToken));

    [HttpGet("sites/{siteId:guid}/locations")]
    [RequiresPermission(Permissions.Helpdesk.Create)]
    [ProducesResponseType(typeof(IReadOnlyList<HelpdeskSiteResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ListLocations(Guid siteId, CancellationToken cancellationToken)
        => ToActionResult(await _requests.ListLocationsAsync(siteId, cancellationToken));

    [HttpGet("agents")]
    [RequiresPermission(Permissions.Helpdesk.Assign)]
    [ProducesResponseType(typeof(IReadOnlyList<AssigneeResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ListAgents([FromQuery] Guid siteId, CancellationToken cancellationToken)
        => ToActionResult(await _requests.ListAgentsAsync(siteId, cancellationToken));

    // -----------------------------------------------------------------
    // Configuration
    // -----------------------------------------------------------------

    [HttpGet("categories")]
    [RequiresPermission(Permissions.Helpdesk.Read)]
    [ProducesResponseType(typeof(IReadOnlyList<RequestCategoryResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ListCategories([FromQuery] bool includeInactive, CancellationToken cancellationToken)
        => ToActionResult(await _configuration.ListCategoriesAsync(includeInactive, cancellationToken));

    [HttpPost("categories")]
    [RequiresPermission(Permissions.Helpdesk.ManageSla)]
    [ProducesResponseType(typeof(RequestCategoryResponse), StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateCategory([FromBody] RequestCategoryRequest request, CancellationToken cancellationToken)
    {
        var result = await _configuration.CreateCategoryAsync(request, cancellationToken);
        return ToCreatedResult(result, nameof(ListCategories), new { });
    }

    [HttpPut("categories/{id:guid}")]
    [RequiresPermission(Permissions.Helpdesk.ManageSla)]
    [ProducesResponseType(typeof(RequestCategoryResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateCategory(Guid id, [FromBody] RequestCategoryRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _configuration.UpdateCategoryAsync(id, request, cancellationToken));

    [HttpGet("sla-policies")]
    [RequiresPermission(Permissions.Helpdesk.Read)]
    [ProducesResponseType(typeof(IReadOnlyList<SlaPolicyResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ListPolicies(CancellationToken cancellationToken)
        => ToActionResult(await _configuration.ListPoliciesAsync(cancellationToken));

    [HttpPost("sla-policies")]
    [RequiresPermission(Permissions.Helpdesk.ManageSla)]
    [ProducesResponseType(typeof(SlaPolicyResponse), StatusCodes.Status201Created)]
    public async Task<IActionResult> CreatePolicy([FromBody] SlaPolicyRequest request, CancellationToken cancellationToken)
    {
        var result = await _configuration.CreatePolicyAsync(request, cancellationToken);
        return ToCreatedResult(result, nameof(ListPolicies), new { });
    }

    [HttpPut("sla-policies/{id:guid}")]
    [RequiresPermission(Permissions.Helpdesk.ManageSla)]
    [ProducesResponseType(typeof(SlaPolicyResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdatePolicy(Guid id, [FromBody] SlaPolicyRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _configuration.UpdatePolicyAsync(id, request, cancellationToken));

    [HttpDelete("sla-policies/{id:guid}")]
    [RequiresPermission(Permissions.Helpdesk.ManageSla)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeletePolicy(Guid id, CancellationToken cancellationToken)
        => ToActionResult(await _configuration.DeletePolicyAsync(id, cancellationToken));

    private async Task<IActionResult> Act(Guid id, ServiceRequestAction action, ServiceRequestActionRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _requests.ApplyAsync(id, action, request, cancellationToken));
}
