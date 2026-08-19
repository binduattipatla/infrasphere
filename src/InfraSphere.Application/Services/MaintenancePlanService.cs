using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Maintenance;
using InfraSphere.Domain.Constants;
using InfraSphere.Domain.Entities;
using InfraSphere.Domain.Enums;

namespace InfraSphere.Application.Services;

/// <summary>
/// Raises preventive work for plans that have fallen due.
/// </summary>
/// <remarks>
/// <para><b>Idempotent.</b> A job is identified by plan, asset and due date. Before raising
/// one the generator asks whether it exists, and the unique index
/// <c>ix_work_orders_plan_asset_planned_for</c> refuses a duplicate even if two runs race.
/// Running twice for the same moment raises nothing the second time.</para>
/// <para><b>Site-local.</b> "Due today" is today at the site, in its time zone.</para>
/// <para><b>Catching up.</b> A plan that has missed several due dates — the scheduler was
/// off for a month — raises one job, for the most recent date that has arrived, and records
/// how many it skipped. Twelve back-dated jobs for a monthly inspection would be noise
/// nobody could act on.</para>
/// </remarks>
public sealed class PpmGenerator : IPpmGenerator
{
    /// <summary>The furthest ahead any plan's lead time can look, bounding the query.</summary>
    private const int MaxLeadDays = 90;

    private readonly IMaintenancePlanRepository _plans;
    private readonly IWorkOrderRepository _workOrders;
    private readonly IAssetRepository _assets;
    private readonly IAssetCategoryRepository _categories;
    private readonly IUnitOfWork _unitOfWork;

    public PpmGenerator(
        IMaintenancePlanRepository plans,
        IWorkOrderRepository workOrders,
        IAssetRepository assets,
        IAssetCategoryRepository categories,
        IUnitOfWork unitOfWork)
    {
        _plans = plans;
        _workOrders = workOrders;
        _assets = assets;
        _categories = categories;
        _unitOfWork = unitOfWork;
    }

    public async Task<PpmGenerationResponse> GenerateAsync(DateTime utcNow, SiteScope scope, CancellationToken cancellationToken = default)
    {
        // A day of slack either side covers every time zone; the exact test is per plan.
        var horizon = DateOnly.FromDateTime(utcNow).AddDays(MaxLeadDays + 1);
        var due = await _plans.ListDueAsync(horizon, scope, cancellationToken);

        var processed = 0;
        var created = 0;
        var skipped = 0;

        foreach (var plan in due)
        {
            var today = SiteClock.Today(plan.Site.TimezoneId, utcNow);
            if (plan.NextDueOn.AddDays(-plan.LeadDays) > today)
            {
                continue;
            }

            // Roll forward past due dates that have already gone by, to the latest one
            // that has arrived.
            while (plan.Advance(plan.NextDueOn) <= today)
            {
                plan.NextDueOn = plan.Advance(plan.NextDueOn);
                skipped++;
            }

            var dueOn = plan.NextDueOn;
            var targets = await TargetsAsync(plan, cancellationToken);

            foreach (var asset in targets)
            {
                if (await _workOrders.ExistsForPlanAsync(plan.Id, asset.Id, dueOn, cancellationToken))
                {
                    continue;
                }

                _workOrders.Add(Raise(plan, asset, dueOn, utcNow));
                created++;
            }

            plan.NextDueOn = plan.Advance(dueOn);
            plan.LastGeneratedAtUtc = utcNow;
            processed++;

            // One plan, one commit: a failure on one plan's data does not lose the work
            // already raised for the others.
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return new PpmGenerationResponse { PlansProcessed = processed, WorkOrdersCreated = created, DueDatesSkipped = skipped };
    }

    private async Task<IReadOnlyList<Asset>> TargetsAsync(MaintenancePlan plan, CancellationToken cancellationToken)
    {
        if (plan.AssetId is { } assetId)
        {
            var asset = await _assets.FindByIdAsync(assetId, cancellationToken);
            return asset is { CanBeMaintained: true } ? new[] { asset } : Array.Empty<Asset>();
        }

        var category = plan.CategoryId is { } categoryId ? await _categories.FindByIdAsync(categoryId, cancellationToken) : null;
        return category is null
            ? Array.Empty<Asset>()
            : await _assets.ListMaintainableAsync(plan.SiteId, category.Path, cancellationToken);
    }

    private static WorkOrder Raise(MaintenancePlan plan, Asset asset, DateOnly dueOn, DateTime utcNow)
    {
        var workOrder = new WorkOrder
        {
            Id = Guid.NewGuid(),
            Type = WorkOrderType.Preventive,
            Priority = plan.Priority,
            Title = $"{plan.Name} — {asset.AssetTag}",
            Description = plan.Instructions,
            SiteId = plan.SiteId,
            AssetId = asset.Id,
            LocationId = asset.LocationId,
            DueAtUtc = SiteClock.StartOfDayUtc(plan.Site.TimezoneId, dueOn),
            MaintenancePlanId = plan.Id,
            PlannedFor = dueOn
        };

        // The plan was the approval: its cost was accepted when it was set up.
        workOrder.MarkPreApproved(utcNow);

        foreach (var task in plan.Tasks.OrderBy(t => t.Sequence))
        {
            workOrder.Tasks.Add(new WorkOrderTask
            {
                Id = Guid.NewGuid(),
                WorkOrderId = workOrder.Id,
                Sequence = task.Sequence,
                Description = task.Description
            });
        }

        workOrder.Logs.Add(new WorkOrderLog
        {
            WorkOrderId = workOrder.Id,
            Type = WorkOrderLogType.StatusChange,
            CreatedAtUtc = utcNow,
            ActorEmail = "scheduler",
            ToStatus = WorkOrderStatus.Approved,
            Notes = $"Raised by plan “{plan.Name}” for {dueOn:yyyy-MM-dd}"
        });

        return workOrder;
    }
}

/// <summary>
/// Maintenance plans: the schedules preventive work is raised from.
/// </summary>
public sealed class MaintenancePlanService : IMaintenancePlanService
{
    private readonly IMaintenancePlanRepository _plans;
    private readonly IAssetRepository _assets;
    private readonly IAssetCategoryRepository _categories;
    private readonly ISiteRepository _sites;
    private readonly ISiteScopeProvider _scope;
    private readonly IPpmGenerator _generator;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IDateTimeProvider _clock;
    private readonly IAuditLogger _audit;
    private readonly ICurrentUser _currentUser;

    public MaintenancePlanService(
        IMaintenancePlanRepository plans,
        IAssetRepository assets,
        IAssetCategoryRepository categories,
        ISiteRepository sites,
        ISiteScopeProvider scope,
        IPpmGenerator generator,
        IUnitOfWork unitOfWork,
        IDateTimeProvider clock,
        IAuditLogger audit,
        ICurrentUser currentUser)
    {
        _plans = plans;
        _assets = assets;
        _categories = categories;
        _sites = sites;
        _scope = scope;
        _generator = generator;
        _unitOfWork = unitOfWork;
        _clock = clock;
        _audit = audit;
        _currentUser = currentUser;
    }

    public async Task<Result<IReadOnlyList<MaintenancePlanResponse>>> ListAsync(Guid? siteId, CancellationToken cancellationToken = default)
    {
        var scope = await _scope.GetCurrentAsync(cancellationToken);
        return Result<IReadOnlyList<MaintenancePlanResponse>>.Success(await _plans.ListAsync(scope, siteId, cancellationToken));
    }

    public async Task<Result<MaintenancePlanResponse>> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var scope = await _scope.GetCurrentAsync(cancellationToken);
        var plan = await _plans.GetResponseAsync(id, cancellationToken);

        return plan is null || !scope.Includes(plan.SiteId) ? NotFound() : Result<MaintenancePlanResponse>.Success(plan);
    }

    public async Task<Result<MaintenancePlanResponse>> CreateAsync(CreateMaintenancePlanRequest request, CancellationToken cancellationToken = default)
    {
        var scope = await _scope.GetCurrentAsync(cancellationToken);
        if (!scope.Includes(request.SiteId))
        {
            return Result<MaintenancePlanResponse>.Forbidden(ErrorCodes.SiteOutOfScope, "You do not have access to that site.");
        }

        if (await _sites.FindByIdAsync(request.SiteId, cancellationToken) is null)
        {
            return Result<MaintenancePlanResponse>.NotFound(ErrorCodes.SiteNotFound, "That site does not exist.");
        }

        if ((request.AssetId is null) == (request.CategoryId is null))
        {
            return InvalidTarget("Choose either one asset or one category for the plan.");
        }

        if (request.AssetId is { } assetId)
        {
            var asset = await _assets.FindByIdAsync(assetId, cancellationToken);
            if (asset is null || asset.SiteId != request.SiteId)
            {
                return InvalidTarget("The asset must be at the plan's site.");
            }

            if (!asset.CanBeMaintained)
            {
                return InvalidTarget("This asset has been retired.");
            }
        }

        if (request.CategoryId is { } categoryId && await _categories.FindByIdAsync(categoryId, cancellationToken) is null)
        {
            return InvalidTarget("That category does not exist.");
        }

        var plan = new MaintenancePlan
        {
            Id = Guid.NewGuid(),
            SiteId = request.SiteId,
            AssetId = request.AssetId,
            CategoryId = request.CategoryId,
            IsActive = true
        };

        Apply(plan, request);
        _plans.Add(plan);
        _plans.ReplaceTasks(plan, request.Tasks);

        WriteAudit(plan, "created");
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return await ReloadAsync(plan.Id, cancellationToken);
    }

    public async Task<Result<MaintenancePlanResponse>> UpdateAsync(Guid id, UpdateMaintenancePlanRequest request, CancellationToken cancellationToken = default)
    {
        var scope = await _scope.GetCurrentAsync(cancellationToken);
        var plan = await _plans.FindByIdAsync(id, cancellationToken);
        if (plan is null || !scope.Includes(plan.SiteId))
        {
            return NotFound();
        }

        Apply(plan, request);
        plan.IsActive = request.IsActive;
        _plans.ReplaceTasks(plan, request.Tasks);

        WriteAudit(plan, "updated");
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return await ReloadAsync(plan.Id, cancellationToken);
    }

    public async Task<Result<PpmGenerationResponse>> GenerateDueAsync(CancellationToken cancellationToken = default)
    {
        var scope = await _scope.GetCurrentAsync(cancellationToken);
        return Result<PpmGenerationResponse>.Success(await _generator.GenerateAsync(_clock.UtcNow, scope, cancellationToken));
    }

    private static void Apply(MaintenancePlan plan, MaintenancePlanFieldsRequest request)
    {
        plan.Name = request.Name.Trim();
        plan.Instructions = string.IsNullOrWhiteSpace(request.Instructions) ? null : request.Instructions.Trim();
        plan.IntervalUnit = request.IntervalUnit;
        plan.IntervalValue = request.IntervalValue;
        plan.NextDueOn = request.NextDueOn;
        plan.LeadDays = request.LeadDays;
        plan.Priority = request.Priority;
        plan.EstimatedMinutes = request.EstimatedMinutes;
    }

    private void WriteAudit(MaintenancePlan plan, string change) =>
        _audit.Write(new AuditEntry
        {
            EventType = AuditEvents.MaintenancePlanChanged,
            UserId = _currentUser.UserId,
            ActorEmail = _currentUser.Email,
            EntityType = nameof(MaintenancePlan),
            EntityId = plan.Id.ToString(),
            Details = new Dictionary<string, object?> { ["change"] = change, ["name"] = plan.Name }
        });

    private async Task<Result<MaintenancePlanResponse>> ReloadAsync(Guid id, CancellationToken cancellationToken)
    {
        var plan = await _plans.GetResponseAsync(id, cancellationToken);
        return plan is null ? NotFound() : Result<MaintenancePlanResponse>.Success(plan);
    }

    private static Result<MaintenancePlanResponse> NotFound() =>
        Result<MaintenancePlanResponse>.NotFound(ErrorCodes.MaintenancePlanNotFound, "That maintenance plan does not exist.");

    private static Result<MaintenancePlanResponse> InvalidTarget(string message) =>
        Result<MaintenancePlanResponse>.Invalid(ErrorCodes.MaintenancePlanInvalidTarget, message,
            new Dictionary<string, string[]> { ["assetId"] = new[] { message } });
}
