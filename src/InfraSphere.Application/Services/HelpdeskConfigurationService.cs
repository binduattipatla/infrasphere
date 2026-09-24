using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Helpdesk;
using InfraSphere.Domain.Constants;
using InfraSphere.Domain.Entities;

namespace InfraSphere.Application.Services;

/// <summary>
/// Request categories and SLA policies: what requesters can ask for, and what the
/// helpdesk promises in return.
/// </summary>
/// <remarks>
/// A policy is chosen per ticket as the category's own policy for the priority, else the
/// estate-wide default for that priority. Changing a policy does not touch tickets already
/// raised — each ticket keeps the targets it was given.
/// </remarks>
public sealed class HelpdeskConfigurationService : IHelpdeskConfigurationService
{
    private readonly IHelpdeskConfigurationRepository _configuration;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IAuditLogger _audit;
    private readonly ICurrentUser _currentUser;

    public HelpdeskConfigurationService(IHelpdeskConfigurationRepository configuration, IUnitOfWork unitOfWork, IAuditLogger audit, ICurrentUser currentUser)
    {
        _configuration = configuration;
        _unitOfWork = unitOfWork;
        _audit = audit;
        _currentUser = currentUser;
    }

    public async Task<Result<IReadOnlyList<RequestCategoryResponse>>> ListCategoriesAsync(bool includeInactive, CancellationToken cancellationToken = default)
    {
        var categories = await _configuration.ListCategoriesAsync(includeInactive, cancellationToken);
        return Result<IReadOnlyList<RequestCategoryResponse>>.Success(categories.Select(ToResponse).ToList());
    }

    public async Task<Result<RequestCategoryResponse>> CreateCategoryAsync(RequestCategoryRequest request, CancellationToken cancellationToken = default)
    {
        var code = request.Code.Trim().ToUpperInvariant();
        if (await _configuration.CategoryCodeExistsAsync(code, null, cancellationToken))
        {
            return Result<RequestCategoryResponse>.Conflict(ErrorCodes.RequestCategoryCodeAlreadyInUse, $"A category with code {code} already exists.");
        }

        var category = new RequestCategory { Id = Guid.NewGuid(), Code = code };
        Apply(category, request);
        _configuration.AddCategory(category);

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return Result<RequestCategoryResponse>.Success(ToResponse(category));
    }

    public async Task<Result<RequestCategoryResponse>> UpdateCategoryAsync(Guid id, RequestCategoryRequest request, CancellationToken cancellationToken = default)
    {
        var category = await _configuration.FindCategoryAsync(id, cancellationToken);
        if (category is null)
        {
            return Result<RequestCategoryResponse>.NotFound(ErrorCodes.RequestCategoryNotFound, "That category does not exist.");
        }

        var code = request.Code.Trim().ToUpperInvariant();
        if (await _configuration.CategoryCodeExistsAsync(code, id, cancellationToken))
        {
            return Result<RequestCategoryResponse>.Conflict(ErrorCodes.RequestCategoryCodeAlreadyInUse, $"A category with code {code} already exists.");
        }

        category.Code = code;
        Apply(category, request);

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return Result<RequestCategoryResponse>.Success(ToResponse(category));
    }

    public async Task<Result<IReadOnlyList<SlaPolicyResponse>>> ListPoliciesAsync(CancellationToken cancellationToken = default) =>
        Result<IReadOnlyList<SlaPolicyResponse>>.Success(await _configuration.ListPoliciesAsync(cancellationToken));

    public async Task<Result<SlaPolicyResponse>> CreatePolicyAsync(SlaPolicyRequest request, CancellationToken cancellationToken = default)
    {
        var invalid = await ValidateAsync(request, null, cancellationToken);
        if (invalid is not null)
        {
            return invalid;
        }

        var policy = new SlaPolicy { Id = Guid.NewGuid() };
        Apply(policy, request);
        _configuration.AddPolicy(policy);

        Audit(policy, "created");
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await ReloadAsync(policy.Id, cancellationToken);
    }

    public async Task<Result<SlaPolicyResponse>> UpdatePolicyAsync(Guid id, SlaPolicyRequest request, CancellationToken cancellationToken = default)
    {
        var policy = await _configuration.FindPolicyByIdAsync(id, cancellationToken);
        if (policy is null)
        {
            return Result<SlaPolicyResponse>.NotFound(ErrorCodes.SlaPolicyNotFound, "That SLA policy does not exist.");
        }

        var invalid = await ValidateAsync(request, id, cancellationToken);
        if (invalid is not null)
        {
            return invalid;
        }

        Apply(policy, request);
        Audit(policy, "updated");

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await ReloadAsync(policy.Id, cancellationToken);
    }

    public async Task<Result> DeletePolicyAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var policy = await _configuration.FindPolicyByIdAsync(id, cancellationToken);
        if (policy is null)
        {
            return Result.NotFound(ErrorCodes.SlaPolicyNotFound, "That SLA policy does not exist.");
        }

        _configuration.RemovePolicy(policy);
        Audit(policy, "deleted");

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    private async Task<Result<SlaPolicyResponse>?> ValidateAsync(SlaPolicyRequest request, Guid? excludingId, CancellationToken cancellationToken)
    {
        if (request.ResolutionMinutes < request.ResponseMinutes)
        {
            return Result<SlaPolicyResponse>.Invalid(ErrorCodes.InvalidRequest, "The resolution target cannot be shorter than the response target.",
                new Dictionary<string, string[]> { ["resolutionMinutes"] = new[] { "Must be at least the response target." } });
        }

        if (request.CategoryId is { } categoryId && await _configuration.FindCategoryAsync(categoryId, cancellationToken) is null)
        {
            return Result<SlaPolicyResponse>.NotFound(ErrorCodes.RequestCategoryNotFound, "That category does not exist.");
        }

        if (await _configuration.PolicyExistsAsync(request.CategoryId, request.Priority, excludingId, cancellationToken))
        {
            return Result<SlaPolicyResponse>.Conflict(ErrorCodes.SlaPolicyAlreadyExists, "There is already a policy for that category and priority. Edit it instead.");
        }

        return null;
    }

    private void Audit(SlaPolicy policy, string change) =>
        _audit.Write(new AuditEntry
        {
            EventType = AuditEvents.SlaPolicyChanged,
            UserId = _currentUser.UserId,
            ActorEmail = _currentUser.Email,
            EntityType = nameof(SlaPolicy),
            EntityId = policy.Id.ToString(),
            Details = new Dictionary<string, object?>
            {
                ["change"] = change,
                ["categoryId"] = policy.CategoryId,
                ["priority"] = policy.Priority.ToString(),
                ["responseMinutes"] = policy.ResponseMinutes,
                ["resolutionMinutes"] = policy.ResolutionMinutes
            }
        });

    private async Task<Result<SlaPolicyResponse>> ReloadAsync(Guid id, CancellationToken cancellationToken)
    {
        var policy = (await _configuration.ListPoliciesAsync(cancellationToken)).FirstOrDefault(p => p.Id == id);
        return policy is null
            ? Result<SlaPolicyResponse>.NotFound(ErrorCodes.SlaPolicyNotFound, "That SLA policy does not exist.")
            : Result<SlaPolicyResponse>.Success(policy);
    }

    private static void Apply(RequestCategory category, RequestCategoryRequest request)
    {
        category.Name = request.Name.Trim();
        category.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        category.DefaultPriority = request.DefaultPriority;
        category.IsActive = request.IsActive;
    }

    private static void Apply(SlaPolicy policy, SlaPolicyRequest request)
    {
        policy.CategoryId = request.CategoryId;
        policy.Priority = request.Priority;
        policy.ResponseMinutes = request.ResponseMinutes;
        policy.ResolutionMinutes = request.ResolutionMinutes;
    }

    private static RequestCategoryResponse ToResponse(RequestCategory c) => new()
    {
        Id = c.Id,
        Code = c.Code,
        Name = c.Name,
        Description = c.Description,
        DefaultPriority = c.DefaultPriority,
        IsActive = c.IsActive
    };
}
