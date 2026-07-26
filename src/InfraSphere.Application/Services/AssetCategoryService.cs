using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Assets;
using InfraSphere.Domain.Entities;

namespace InfraSphere.Application.Services;

/// <summary>
/// The estate-wide classification tree: HVAC → Chiller → Centrifugal.
/// </summary>
/// <remarks>
/// A category's parent and code are fixed at creation. Both are part of the materialised
/// path of every descendant, so changing either means rewriting a subtree and guarding
/// against cycles; that is a reorganisation tool for a later sprint, not an edit. What
/// can change is everything else, including retiring the category from use.
/// </remarks>
public sealed class AssetCategoryService : IAssetCategoryService
{
    /// <summary>Mirrors the column length of <c>asset_categories.path</c>.</summary>
    private const int MaxPathLength = 400;

    private readonly IAssetCategoryRepository _categories;
    private readonly IUnitOfWork _unitOfWork;

    public AssetCategoryService(IAssetCategoryRepository categories, IUnitOfWork unitOfWork)
    {
        _categories = categories;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result<IReadOnlyList<AssetCategoryResponse>>> ListAsync(bool includeInactive, CancellationToken cancellationToken = default)
    {
        var categories = await _categories.ListAsync(includeInactive, cancellationToken);
        return Result<IReadOnlyList<AssetCategoryResponse>>.Success(categories.Select(ToResponse).ToList());
    }

    public async Task<Result<AssetCategoryResponse>> CreateAsync(CreateAssetCategoryRequest request, CancellationToken cancellationToken = default)
    {
        var code = request.Code.Trim().ToUpperInvariant();

        AssetCategory? parent = null;
        if (request.ParentCategoryId is { } parentId)
        {
            parent = await _categories.FindByIdAsync(parentId, cancellationToken);
            if (parent is null)
            {
                return Result<AssetCategoryResponse>.NotFound(ErrorCodes.CategoryNotFound, "The parent category does not exist.");
            }

            if (!parent.IsActive)
            {
                return Result<AssetCategoryResponse>.Invalid(
                    ErrorCodes.CategoryInactive,
                    "The parent category is inactive. Reactivate it before adding to it.",
                    new Dictionary<string, string[]> { ["parentCategoryId"] = new[] { "This category is inactive." } });
            }
        }

        if (await _categories.CodeExistsAsync(code, cancellationToken))
        {
            return Result<AssetCategoryResponse>.Conflict(ErrorCodes.CategoryCodeAlreadyInUse, $"A category with code {code} already exists.");
        }

        var path = AssetCategory.BuildPath(parent, code);
        if (path.Length > MaxPathLength)
        {
            return Result<AssetCategoryResponse>.Invalid(
                ErrorCodes.PathTooLong,
                "The category tree is too deep at this point. Use a shorter code or a shallower parent.");
        }

        var category = new AssetCategory
        {
            Id = Guid.NewGuid(),
            ParentCategoryId = parent?.Id,
            Code = code,
            Name = request.Name.Trim(),
            Description = Clean(request.Description),
            Path = path,
            Depth = parent is null ? 0 : parent.Depth + 1,
            DefaultCriticality = request.DefaultCriticality,
            ExpectedLifeMonths = request.ExpectedLifeMonths,
            IsActive = true
        };

        _categories.Add(category);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result<AssetCategoryResponse>.Success(ToResponse(category));
    }

    public async Task<Result<AssetCategoryResponse>> UpdateAsync(Guid id, UpdateAssetCategoryRequest request, CancellationToken cancellationToken = default)
    {
        var category = await _categories.FindByIdAsync(id, cancellationToken);
        if (category is null)
        {
            return Result<AssetCategoryResponse>.NotFound(ErrorCodes.CategoryNotFound, "That category does not exist.");
        }

        category.Name = request.Name.Trim();
        category.Description = Clean(request.Description);
        category.DefaultCriticality = request.DefaultCriticality;
        category.ExpectedLifeMonths = request.ExpectedLifeMonths;
        category.IsActive = request.IsActive;

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result<AssetCategoryResponse>.Success(ToResponse(category));
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static AssetCategoryResponse ToResponse(AssetCategory category) => new()
    {
        Id = category.Id,
        ParentCategoryId = category.ParentCategoryId,
        Code = category.Code,
        Name = category.Name,
        Description = category.Description,
        Path = category.Path,
        Depth = category.Depth,
        DefaultCriticality = category.DefaultCriticality,
        ExpectedLifeMonths = category.ExpectedLifeMonths,
        IsActive = category.IsActive
    };
}
