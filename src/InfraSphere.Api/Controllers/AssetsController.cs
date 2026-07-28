using InfraSphere.Api.Authorization;
using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Assets;
using InfraSphere.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace InfraSphere.Api.Controllers;

/// <summary>
/// The asset register and its classification tree.
/// </summary>
/// <remarks>
/// Every asset endpoint is also scoped by site: an asset at a site the caller cannot see
/// answers 404, the same as one that does not exist.
/// </remarks>
[Authorize]
public sealed class AssetsController : ApiControllerBase
{
    private readonly IAssetService _assets;
    private readonly IAssetCategoryService _categories;

    public AssetsController(IAssetService assets, IAssetCategoryService categories)
    {
        _assets = assets;
        _categories = categories;
    }

    /// <summary>Paged, filterable register. Retired and disposed assets are left out unless asked for.</summary>
    [HttpGet]
    [RequiresPermission(Permissions.Assets.Read)]
    [ProducesResponseType(typeof(PagedResult<AssetSummaryResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Search([FromQuery] AssetSearchQuery query, CancellationToken cancellationToken)
        => ToActionResult(await _assets.SearchAsync(query, cancellationToken));

    [HttpGet("{id:guid}")]
    [RequiresPermission(Permissions.Assets.Read)]
    [ProducesResponseType(typeof(AssetDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
        => ToActionResult(await _assets.GetByIdAsync(id, cancellationToken));

    /// <summary>The asset's lifecycle timeline, newest first.</summary>
    [HttpGet("{id:guid}/history")]
    [RequiresPermission(Permissions.Assets.Read)]
    [ProducesResponseType(typeof(IReadOnlyList<AssetLifecycleEventResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetHistory(Guid id, CancellationToken cancellationToken)
        => ToActionResult(await _assets.GetHistoryAsync(id, cancellationToken));

    [HttpPost]
    [RequiresPermission(Permissions.Assets.Create)]
    [ProducesResponseType(typeof(AssetDetailResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create([FromBody] CreateAssetRequest request, CancellationToken cancellationToken)
    {
        var result = await _assets.CreateAsync(request, cancellationToken);
        return ToCreatedResult(result, nameof(GetById), new { id = result.Value?.Id });
    }

    /// <summary>
    /// Edits the master record. Send the <c>version</c> you loaded; a stale one is a 409
    /// <c>conflict.concurrent_update</c>. Site, location and status have their own endpoints.
    /// </summary>
    [HttpPut("{id:guid}")]
    [RequiresPermission(Permissions.Assets.Update)]
    [ProducesResponseType(typeof(AssetDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateAssetRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _assets.UpdateAsync(id, request, cancellationToken));

    /// <summary>InService, UnderMaintenance or OutOfService. The first move out of Planned commissions the asset.</summary>
    [HttpPost("{id:guid}/status")]
    [RequiresPermission(Permissions.Assets.Update)]
    [ProducesResponseType(typeof(AssetDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ChangeStatus(Guid id, [FromBody] ChangeAssetStatusRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _assets.ChangeStatusAsync(id, request, cancellationToken));

    /// <summary>
    /// Relocates within the site, or transfers to another. Under <c>assets.transfer</c>
    /// either way, because a transfer changes who can see the asset.
    /// </summary>
    [HttpPost("{id:guid}/move")]
    [RequiresPermission(Permissions.Assets.Transfer)]
    [ProducesResponseType(typeof(AssetDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Move(Guid id, [FromBody] MoveAssetRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _assets.MoveAsync(id, request, cancellationToken));

    [HttpPost("{id:guid}/retire")]
    [RequiresPermission(Permissions.Assets.Retire)]
    [ProducesResponseType(typeof(AssetDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Retire(Guid id, [FromBody] RetireAssetRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _assets.RetireAsync(id, request, cancellationToken));

    /// <summary>Records that the asset has left the estate. Terminal. Retires it first if needed.</summary>
    [HttpPost("{id:guid}/dispose")]
    [RequiresPermission(Permissions.Assets.Retire)]
    [ProducesResponseType(typeof(AssetDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> MarkDisposed(Guid id, [FromBody] RetireAssetRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _assets.DisposeAsync(id, request, cancellationToken));

    /// <summary>The classification tree, ordered by path.</summary>
    [HttpGet("categories")]
    [RequiresPermission(Permissions.Assets.Read)]
    [ProducesResponseType(typeof(IReadOnlyList<AssetCategoryResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ListCategories([FromQuery] bool includeInactive, CancellationToken cancellationToken)
        => ToActionResult(await _categories.ListAsync(includeInactive, cancellationToken));

    [HttpPost("categories")]
    [RequiresPermission(Permissions.Assets.ManageCategories)]
    [ProducesResponseType(typeof(AssetCategoryResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateCategory([FromBody] CreateAssetCategoryRequest request, CancellationToken cancellationToken)
    {
        var result = await _categories.CreateAsync(request, cancellationToken);
        return ToCreatedResult(result, nameof(ListCategories), new { });
    }

    /// <summary>Name, description, defaults and whether it is in use. Code and parent are fixed once created.</summary>
    [HttpPut("categories/{id:guid}")]
    [RequiresPermission(Permissions.Assets.ManageCategories)]
    [ProducesResponseType(typeof(AssetCategoryResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateCategory(Guid id, [FromBody] UpdateAssetCategoryRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _categories.UpdateAsync(id, request, cancellationToken));
}
