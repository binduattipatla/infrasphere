using InfraSphere.Api.Authorization;
using InfraSphere.Application.Abstractions;
using InfraSphere.Application.DTOs.Assets;
using InfraSphere.Application.DTOs.Sites;
using InfraSphere.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace InfraSphere.Api.Controllers;

/// <summary>
/// Sites, and the tree of locations beneath each one.
/// </summary>
[Authorize]
public sealed class SitesController : ApiControllerBase
{
    private readonly ISiteService _sites;
    private readonly ILocationService _locations;

    public SitesController(ISiteService sites, ILocationService locations)
    {
        _sites = sites;
        _locations = locations;
    }

    /// <summary>Every site on the estate, active or not. For administration.</summary>
    [HttpGet]
    [RequiresPermission(Permissions.Sites.Read)]
    [ProducesResponseType(typeof(IReadOnlyList<SiteResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
        => ToActionResult(await _sites.ListAsync(cancellationToken));

    /// <summary>
    /// The active sites the caller may act on. Needs no permission beyond a session: it
    /// is what a site picker offers, and knowing your own sites reveals nothing.
    /// </summary>
    [HttpGet("accessible")]
    [ProducesResponseType(typeof(IReadOnlyList<SiteResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ListAccessible(CancellationToken cancellationToken)
        => ToActionResult(await _sites.ListAccessibleAsync(cancellationToken));

    [HttpGet("{id:guid}")]
    [RequiresPermission(Permissions.Sites.Read)]
    [ProducesResponseType(typeof(SiteResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
        => ToActionResult(await _sites.GetByIdAsync(id, cancellationToken));

    [HttpPost]
    [RequiresPermission(Permissions.Sites.Manage)]
    [ProducesResponseType(typeof(SiteResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create([FromBody] CreateSiteRequest request, CancellationToken cancellationToken)
    {
        var result = await _sites.CreateAsync(request, cancellationToken);
        return ToCreatedResult(result, nameof(GetById), new { id = result.Value?.Id });
    }

    /// <summary>Everything but the code, which is fixed once created.</summary>
    [HttpPut("{id:guid}")]
    [RequiresPermission(Permissions.Sites.Manage)]
    [ProducesResponseType(typeof(SiteResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateSiteRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _sites.UpdateAsync(id, request, cancellationToken));

    /// <summary>The site's location tree, ordered by path. A site outside the caller's scope is a 404.</summary>
    [HttpGet("{siteId:guid}/locations")]
    [RequiresPermission(Permissions.Assets.Read)]
    [ProducesResponseType(typeof(IReadOnlyList<LocationResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ListLocations(Guid siteId, [FromQuery] bool includeInactive, CancellationToken cancellationToken)
        => ToActionResult(await _locations.ListAsync(siteId, includeInactive, cancellationToken));

    [HttpPost("{siteId:guid}/locations")]
    [RequiresPermission(Permissions.Sites.Manage)]
    [ProducesResponseType(typeof(LocationResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateLocation(Guid siteId, [FromBody] CreateLocationRequest request, CancellationToken cancellationToken)
    {
        var result = await _locations.CreateAsync(siteId, request, cancellationToken);
        return ToCreatedResult(result, nameof(ListLocations), new { siteId });
    }

    /// <summary>Type, name, area and whether it is in use. Code and parent are fixed once created.</summary>
    [HttpPut("{siteId:guid}/locations/{id:guid}")]
    [RequiresPermission(Permissions.Sites.Manage)]
    [ProducesResponseType(typeof(LocationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateLocation(Guid siteId, Guid id, [FromBody] UpdateLocationRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _locations.UpdateAsync(siteId, id, request, cancellationToken));
}
