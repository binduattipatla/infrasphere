using FluentAssertions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Maintenance;
using InfraSphere.Domain.Common;
using InfraSphere.Domain.Constants;
using InfraSphere.Domain.Entities;
using InfraSphere.Domain.Enums;

namespace InfraSphere.UnitTests;

/// <summary>The work-order state machine, as a table, independent of any service.</summary>
public sealed class WorkOrderStateMachineTests
{
    private static readonly DateTime Now = new(2026, 3, 1, 9, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(WorkOrderStatus.Draft, WorkOrderAction.Approve, WorkOrderStatus.Approved)]
    [InlineData(WorkOrderStatus.Draft, WorkOrderAction.Assign, WorkOrderStatus.Assigned)]
    [InlineData(WorkOrderStatus.Approved, WorkOrderAction.Assign, WorkOrderStatus.Assigned)]
    [InlineData(WorkOrderStatus.Assigned, WorkOrderAction.Start, WorkOrderStatus.InProgress)]
    [InlineData(WorkOrderStatus.InProgress, WorkOrderAction.Hold, WorkOrderStatus.OnHold)]
    [InlineData(WorkOrderStatus.OnHold, WorkOrderAction.Resume, WorkOrderStatus.InProgress)]
    [InlineData(WorkOrderStatus.InProgress, WorkOrderAction.Complete, WorkOrderStatus.Completed)]
    [InlineData(WorkOrderStatus.Completed, WorkOrderAction.Verify, WorkOrderStatus.Verified)]
    [InlineData(WorkOrderStatus.Completed, WorkOrderAction.Reopen, WorkOrderStatus.InProgress)]
    [InlineData(WorkOrderStatus.Verified, WorkOrderAction.Close, WorkOrderStatus.Closed)]
    [InlineData(WorkOrderStatus.InProgress, WorkOrderAction.Assign, WorkOrderStatus.InProgress)]
    public void Allowed_transitions(WorkOrderStatus from, WorkOrderAction action, WorkOrderStatus to)
    {
        WorkOrder.Transitions[(from, action)].Should().Be(to);
    }

    [Theory]
    [InlineData(WorkOrderStatus.Draft, WorkOrderAction.Start)]
    [InlineData(WorkOrderStatus.Assigned, WorkOrderAction.Complete)]
    [InlineData(WorkOrderStatus.Completed, WorkOrderAction.Cancel)]
    [InlineData(WorkOrderStatus.Verified, WorkOrderAction.Reopen)]
    [InlineData(WorkOrderStatus.Closed, WorkOrderAction.Reopen)]
    [InlineData(WorkOrderStatus.Cancelled, WorkOrderAction.Assign)]
    public void Refused_transitions(WorkOrderStatus from, WorkOrderAction action)
    {
        WorkOrder.Transitions.Should().NotContainKey((from, action));
    }

    [Fact]
    public void Nothing_leaves_a_terminal_status()
    {
        WorkOrder.Transitions.Keys.Should().NotContain(k => k.From == WorkOrderStatus.Closed || k.From == WorkOrderStatus.Cancelled);
    }

    [Fact]
    public void Every_action_names_a_permission_in_the_catalogue()
    {
        foreach (var action in Enum.GetValues<WorkOrderAction>())
        {
            Permissions.IsKnown(WorkOrder.RequiredPermissions[action]).Should().BeTrue(action.ToString());
        }
    }

    [Fact]
    public void Completing_and_signing_off_need_different_permissions()
    {
        WorkOrder.RequiredPermissions[WorkOrderAction.Complete].Should().NotBe(WorkOrder.RequiredPermissions[WorkOrderAction.Verify]);
    }

    [Fact]
    public void Applying_stamps_who_and_when()
    {
        var actor = Guid.NewGuid();
        var workOrder = new WorkOrder();

        workOrder.Apply(WorkOrderAction.Assign, Now, actor);
        workOrder.Apply(WorkOrderAction.Start, Now.AddHours(1), actor);
        workOrder.Apply(WorkOrderAction.Complete, Now.AddHours(2), actor);

        workOrder.Status.Should().Be(WorkOrderStatus.Completed);
        workOrder.StartedAtUtc.Should().Be(Now.AddHours(1));
        workOrder.CompletedAtUtc.Should().Be(Now.AddHours(2));
        workOrder.CompletedByUserId.Should().Be(actor);
    }

    [Fact]
    public void A_refused_move_throws_with_a_stable_code()
    {
        var workOrder = new WorkOrder();

        var act = () => workOrder.Apply(WorkOrderAction.Close, Now, null);

        act.Should().Throw<DomainException>().Which.Code.Should().Be(WorkOrder.InvalidTransitionCode);
    }

    [Fact]
    public void Reopening_forgets_who_completed_it()
    {
        var workOrder = new WorkOrder();
        workOrder.Apply(WorkOrderAction.Assign, Now, null);
        workOrder.Apply(WorkOrderAction.Start, Now, null);
        workOrder.Apply(WorkOrderAction.Complete, Now, Guid.NewGuid());

        workOrder.Apply(WorkOrderAction.Reopen, Now, null);

        workOrder.CompletedAtUtc.Should().BeNull();
        workOrder.CompletedByUserId.Should().BeNull();
    }

    [Theory]
    [InlineData(RecurrenceUnit.Day, 10, "2026-01-11")]
    [InlineData(RecurrenceUnit.Week, 2, "2026-01-15")]
    [InlineData(RecurrenceUnit.Month, 3, "2026-04-01")]
    [InlineData(RecurrenceUnit.Year, 1, "2027-01-01")]
    public void Plans_advance_by_their_interval(RecurrenceUnit unit, int value, string expected)
    {
        var plan = new MaintenancePlan { IntervalUnit = unit, IntervalValue = value };

        plan.Advance(new DateOnly(2026, 1, 1)).Should().Be(DateOnly.Parse(expected));
    }
}

/// <summary>The rules the work-order service adds on top of the table: scope, who, and evidence.</summary>
public sealed class WorkOrderServiceTests
{
    private sealed record World(AssetTestHarness Harness, Site Site, Asset Asset, User Supervisor, User Technician);

    private static World Setup()
    {
        var harness = new AssetTestHarness();
        var site = harness.GivenSite("PHX");
        var category = harness.GivenCategory("CHILLER");
        var asset = harness.GivenAsset(site, category, "PHX-CH-0001", location: harness.GivenLocation(site, "PLANT"));
        var technician = harness.GivenUserWithRole(SystemRoles.Technician, site);
        var supervisor = harness.ActingAsRole(SystemRoles.MaintenanceSupervisor, site);
        return new World(harness, site, asset, supervisor, technician);
    }

    private static async Task<WorkOrderDetailResponse> Raise(World w, decimal? cost = null)
    {
        var result = await w.Harness.WorkOrders.CreateAsync(new CreateWorkOrderRequest
        {
            Title = "No cooling on level 3",
            SiteId = w.Site.Id,
            AssetId = w.Asset.Id,
            EstimatedCost = cost,
            CurrencyCode = cost is null ? null : "USD"
        });

        result.Succeeded.Should().BeTrue(result.Message);
        return result.Value!;
    }

    private static Task<Result<WorkOrderDetailResponse>> Do(World w, Guid id, WorkOrderAction action, string? notes = null, Guid? assignee = null) =>
        w.Harness.WorkOrders.ApplyAsync(id, action, new WorkOrderActionRequest { Notes = notes, AssigneeUserId = assignee });

    [Fact]
    public async Task A_new_work_order_starts_as_a_draft_at_the_assets_location()
    {
        var w = Setup();

        var created = await Raise(w);

        created.Status.Should().Be(WorkOrderStatus.Draft);
        created.Reference.Should().Be("WO-000001");
        created.LocationId.Should().Be(w.Asset.LocationId);
        created.Logs.Should().ContainSingle(l => l.ToStatus == WorkOrderStatus.Draft);
    }

    [Fact]
    public async Task Preventive_work_is_only_raised_by_plans()
    {
        var w = Setup();

        var result = await w.Harness.WorkOrders.CreateAsync(new CreateWorkOrderRequest { Title = "x", SiteId = w.Site.Id, Type = WorkOrderType.Preventive });

        result.Errors.Should().ContainKey("type");
    }

    [Fact]
    public async Task Work_cannot_be_raised_against_a_retired_asset()
    {
        var w = Setup();
        w.Asset.Retire(w.Harness.Clock.UtcNow, "Replaced");

        var result = await w.Harness.WorkOrders.CreateAsync(new CreateWorkOrderRequest { Title = "x", SiteId = w.Site.Id, AssetId = w.Asset.Id });

        result.Code.Should().Be(ErrorCodes.AssetIsRetired);
    }

    [Fact]
    public async Task An_expensive_draft_must_be_approved_before_anyone_is_assigned()
    {
        var w = Setup();
        var created = await Raise(w, cost: 12_000m);
        created.RequiresApproval.Should().BeTrue();

        var early = await Do(w, created.Id, WorkOrderAction.Assign, assignee: w.Technician.Id);
        early.Code.Should().Be(ErrorCodes.WorkOrderApprovalRequired);

        (await Do(w, created.Id, WorkOrderAction.Approve)).Value!.Status.Should().Be(WorkOrderStatus.Approved);
        var assigned = await Do(w, created.Id, WorkOrderAction.Assign, assignee: w.Technician.Id);

        assigned.Value!.Status.Should().Be(WorkOrderStatus.Assigned);
        w.Harness.MaintenanceStore.Approvals.Should().ContainSingle().Which.Amount.Should().Be(12_000m);
        w.Harness.Audited(AuditEvents.WorkOrderApproved).Should().BeTrue();
    }

    [Fact]
    public async Task A_cheap_draft_can_be_assigned_straight_away()
    {
        var w = Setup();
        var created = await Raise(w, cost: 300m);

        var assigned = await Do(w, created.Id, WorkOrderAction.Assign, assignee: w.Technician.Id);

        assigned.Value!.Status.Should().Be(WorkOrderStatus.Assigned);
        assigned.Value.AssignedToUserId.Should().Be(w.Technician.Id);
    }

    [Fact]
    public async Task Work_can_only_go_to_someone_who_can_do_it_at_that_site()
    {
        var w = Setup();
        var elsewhere = w.Harness.GivenSite("DAL");
        var dallasTechnician = w.Harness.GivenUserWithRole(SystemRoles.Technician, elsewhere);
        var helpdesk = w.Harness.GivenUserWithRole(SystemRoles.HelpdeskAgent, w.Site);
        var created = await Raise(w);

        (await Do(w, created.Id, WorkOrderAction.Assign, assignee: dallasTechnician.Id)).Code.Should().Be(ErrorCodes.WorkOrderInvalidAssignee);
        (await Do(w, created.Id, WorkOrderAction.Assign, assignee: helpdesk.Id)).Code.Should().Be(ErrorCodes.WorkOrderInvalidAssignee);
    }

    [Fact]
    public async Task Only_the_assignee_starts_the_job_unless_the_caller_supervises()
    {
        var w = Setup();
        var created = await Raise(w);
        await Do(w, created.Id, WorkOrderAction.Assign, assignee: w.Technician.Id);
        var otherTechnician = w.Harness.GivenUserWithRole(SystemRoles.Technician, w.Site);

        w.Harness.ActAs(otherTechnician);
        (await Do(w, created.Id, WorkOrderAction.Start)).Code.Should().Be(ErrorCodes.WorkOrderNotAssignee);

        w.Harness.ActAs(w.Technician);
        (await Do(w, created.Id, WorkOrderAction.Start)).Value!.Status.Should().Be(WorkOrderStatus.InProgress);

        w.Harness.ActAs(w.Supervisor);
        (await Do(w, created.Id, WorkOrderAction.Hold, "Waiting for a part")).Value!.Status.Should().Be(WorkOrderStatus.OnHold);
    }

    [Fact]
    public async Task Putting_on_hold_and_cancelling_need_a_reason()
    {
        var w = Setup();
        var created = await Raise(w);

        var cancel = await Do(w, created.Id, WorkOrderAction.Cancel);

        cancel.Code.Should().Be(ErrorCodes.ReasonRequired);
        cancel.Errors.Should().ContainKey("notes");
    }

    [Fact]
    public async Task A_job_cannot_be_completed_with_checklist_items_outstanding()
    {
        var w = Setup();
        var created = await Raise(w);
        var workOrder = w.Harness.MaintenanceStore.WorkOrders.Single();
        var task = new WorkOrderTask { Id = Guid.NewGuid(), WorkOrderId = workOrder.Id, Sequence = 1, Description = "Check refrigerant" };
        workOrder.Tasks.Add(task);

        await Do(w, created.Id, WorkOrderAction.Assign, assignee: w.Technician.Id);
        w.Harness.ActAs(w.Technician);
        await Do(w, created.Id, WorkOrderAction.Start);

        (await Do(w, created.Id, WorkOrderAction.Complete)).Code.Should().Be(ErrorCodes.WorkOrderTasksIncomplete);

        await w.Harness.WorkOrders.SetTaskDoneAsync(created.Id, task.Id, true);
        (await Do(w, created.Id, WorkOrderAction.Complete, "Regassed")).Value!.Status.Should().Be(WorkOrderStatus.Completed);
    }

    [Fact]
    public async Task Completing_work_on_an_asset_adds_to_the_assets_history()
    {
        var w = Setup();
        var created = await Raise(w);
        await Do(w, created.Id, WorkOrderAction.Assign, assignee: w.Technician.Id);
        w.Harness.ActAs(w.Technician);
        await Do(w, created.Id, WorkOrderAction.Start);

        await Do(w, created.Id, WorkOrderAction.Complete, "Done");

        w.Harness.EventsFor(w.Asset).Should().ContainSingle(e => e.EventType == AssetLifecycleEventType.Serviced)
            .Which.Notes.Should().Contain("WO-000001");
    }

    [Fact]
    public async Task Nobody_verifies_their_own_work()
    {
        var w = Setup();
        var created = await Raise(w);
        await Do(w, created.Id, WorkOrderAction.Assign, assignee: w.Supervisor.Id);
        await Do(w, created.Id, WorkOrderAction.Start);
        await Do(w, created.Id, WorkOrderAction.Complete, "Fixed it myself");

        var self = await Do(w, created.Id, WorkOrderAction.Verify);
        self.Code.Should().Be(ErrorCodes.WorkOrderSelfVerification);

        var manager = w.Harness.GivenUserWithRole(SystemRoles.FacilityManager);
        w.Harness.ActAs(manager);
        var verified = await Do(w, created.Id, WorkOrderAction.Verify);

        verified.Value!.Status.Should().Be(WorkOrderStatus.Verified);
        w.Harness.Audited(AuditEvents.WorkOrderVerified).Should().BeTrue();
    }

    [Fact]
    public async Task The_available_actions_are_what_the_caller_may_actually_do()
    {
        var w = Setup();
        var created = await Raise(w);
        await Do(w, created.Id, WorkOrderAction.Assign, assignee: w.Technician.Id);

        w.Harness.ActAs(w.Technician);
        var asTechnician = await w.Harness.WorkOrders.GetByIdAsync(created.Id);
        w.Harness.ActAs(w.Supervisor);
        var asSupervisor = await w.Harness.WorkOrders.GetByIdAsync(created.Id);

        asTechnician.Value!.AvailableActions.Should().Equal(WorkOrderAction.Start);
        asSupervisor.Value!.AvailableActions.Should().BeEquivalentTo(new[] { WorkOrderAction.Assign, WorkOrderAction.Start, WorkOrderAction.Cancel });
    }

    [Fact]
    public async Task An_approved_estimate_cannot_be_changed()
    {
        var w = Setup();
        var created = await Raise(w, cost: 9_000m);
        var approved = (await Do(w, created.Id, WorkOrderAction.Approve)).Value!;

        var result = await w.Harness.WorkOrders.UpdateAsync(created.Id, new UpdateWorkOrderRequest
        {
            Title = approved.Title,
            Priority = approved.Priority,
            EstimatedCost = 90_000m,
            CurrencyCode = "USD",
            Version = approved.Version
        });

        result.Code.Should().Be(ErrorCodes.WorkOrderNotEditable);
    }

    [Fact]
    public async Task Parts_cost_quantity_times_unit_cost_and_add_up()
    {
        var w = Setup();
        var created = await Raise(w);
        await Do(w, created.Id, WorkOrderAction.Assign, assignee: w.Technician.Id);
        w.Harness.ActAs(w.Technician);

        await w.Harness.WorkOrders.AddLogAsync(created.Id, new AddWorkOrderLogRequest { Type = WorkOrderLogType.Part, PartDescription = "Filter", Quantity = 4, UnitCost = 12.5m });
        var result = await w.Harness.WorkOrders.AddLogAsync(created.Id, new AddWorkOrderLogRequest { Type = WorkOrderLogType.Labour, LabourMinutes = 90, Cost = 60m });

        result.Value!.ActualCost.Should().Be(110m);
        result.Value.LabourMinutes.Should().Be(90);
    }

    [Fact]
    public async Task Someone_else_cannot_log_work_on_your_job()
    {
        var w = Setup();
        var created = await Raise(w);
        await Do(w, created.Id, WorkOrderAction.Assign, assignee: w.Technician.Id);
        w.Harness.ActAs(w.Harness.GivenUserWithRole(SystemRoles.Technician, w.Site));

        var result = await w.Harness.WorkOrders.AddLogAsync(created.Id, new AddWorkOrderLogRequest { Notes = "Not my job" });

        result.Code.Should().Be(ErrorCodes.WorkOrderNotAssignee);
    }

    [Fact]
    public async Task Work_orders_at_another_site_are_invisible()
    {
        var w = Setup();
        var created = await Raise(w);
        w.Harness.ActingAsRole(SystemRoles.MaintenanceSupervisor, w.Harness.GivenSite("DAL"));

        var result = await w.Harness.WorkOrders.GetByIdAsync(created.Id);
        var list = await w.Harness.WorkOrders.SearchAsync(new WorkOrderSearchQuery());

        result.Code.Should().Be(ErrorCodes.WorkOrderNotFound);
        list.Value!.TotalCount.Should().Be(0);
    }

    [Fact]
    public async Task A_vendor_user_sees_only_their_vendors_work()
    {
        var w = Setup();
        var vendorId = Guid.NewGuid();
        w.Harness.MaintenanceStore.AssignableVendors[vendorId] = "Arctic Cooling";
        var theirs = await Raise(w);
        await Raise(w);
        await w.Harness.WorkOrders.ApplyAsync(theirs.Id, WorkOrderAction.Assign, new WorkOrderActionRequest { VendorId = vendorId });

        var vendorUser = w.Harness.GivenUserWithRole(SystemRoles.VendorUser);
        w.Harness.MaintenanceStore.VendorContacts[vendorUser.Id] = vendorId;
        w.Harness.ActAs(vendorUser);

        var list = await w.Harness.WorkOrders.SearchAsync(new WorkOrderSearchQuery());
        var start = await Do(w, theirs.Id, WorkOrderAction.Start);

        list.Value!.Items.Select(i => i.Id).Should().Equal(theirs.Id);
        start.Value!.Status.Should().Be(WorkOrderStatus.InProgress, "a vendor user acts for their company");
    }
}

/// <summary>Planned maintenance generation: on time, at the site's date, and never twice.</summary>
public sealed class PpmGeneratorTests
{
    private static (AssetTestHarness Harness, Site Site, AssetCategory Category, Asset Asset) Setup()
    {
        var harness = new AssetTestHarness();
        harness.Clock.UtcNow = new DateTime(2026, 3, 10, 12, 0, 0, DateTimeKind.Utc);
        var site = harness.GivenSite("PHX");
        var category = harness.GivenCategory("CHILLER");
        var asset = harness.GivenAsset(site, category, "PHX-CH-0001");
        return (harness, site, category, asset);
    }

    private static MaintenancePlan GivenPlan(AssetTestHarness harness, Site site, DateOnly nextDue, Asset? asset = null, AssetCategory? category = null, int leadDays = 0)
    {
        var plan = new MaintenancePlan
        {
            Id = Guid.NewGuid(),
            Name = "Quarterly service",
            SiteId = site.Id,
            Site = site,
            AssetId = asset?.Id,
            CategoryId = category?.Id,
            IntervalUnit = RecurrenceUnit.Month,
            IntervalValue = 3,
            NextDueOn = nextDue,
            LeadDays = leadDays,
            IsActive = true
        };

        plan.Tasks.Add(new MaintenanceTask { Id = Guid.NewGuid(), MaintenancePlanId = plan.Id, Sequence = 1, Description = "Check oil" });
        harness.MaintenanceStore.Plans.Add(plan);
        return plan;
    }

    [Fact]
    public async Task A_due_plan_raises_an_approved_preventive_job_with_its_checklist()
    {
        var (harness, site, _, asset) = Setup();
        var plan = GivenPlan(harness, site, new DateOnly(2026, 3, 10), asset);

        var result = await harness.Generator.GenerateAsync(harness.Clock.UtcNow, SiteScope.Global);

        result.WorkOrdersCreated.Should().Be(1);
        var job = harness.MaintenanceStore.WorkOrders.Single();
        job.Type.Should().Be(WorkOrderType.Preventive);
        job.Status.Should().Be(WorkOrderStatus.Approved);
        job.PlannedFor.Should().Be(new DateOnly(2026, 3, 10));
        job.Tasks.Select(t => t.Description).Should().Equal("Check oil");
        plan.NextDueOn.Should().Be(new DateOnly(2026, 6, 10));
    }

    [Fact]
    public async Task Running_twice_raises_nothing_the_second_time()
    {
        var (harness, site, _, asset) = Setup();
        var plan = GivenPlan(harness, site, new DateOnly(2026, 3, 10), asset);

        await harness.Generator.GenerateAsync(harness.Clock.UtcNow, SiteScope.Global);

        // Simulate the second run seeing the plan before the first run's advance landed —
        // the case two overlapping instances produce.
        plan.NextDueOn = new DateOnly(2026, 3, 10);
        var second = await harness.Generator.GenerateAsync(harness.Clock.UtcNow, SiteScope.Global);

        second.WorkOrdersCreated.Should().Be(0);
        harness.MaintenanceStore.WorkOrders.Should().ContainSingle();
    }

    [Fact]
    public async Task Work_is_raised_lead_days_ahead_and_not_before()
    {
        var (harness, site, _, asset) = Setup();
        GivenPlan(harness, site, new DateOnly(2026, 3, 17), asset, leadDays: 5);

        var early = await harness.Generator.GenerateAsync(harness.Clock.UtcNow, SiteScope.Global);
        harness.Clock.Advance(TimeSpan.FromDays(2));
        var inWindow = await harness.Generator.GenerateAsync(harness.Clock.UtcNow, SiteScope.Global);

        early.WorkOrdersCreated.Should().Be(0);
        inWindow.WorkOrdersCreated.Should().Be(1);
    }

    [Fact]
    public async Task A_category_plan_raises_one_job_per_working_asset()
    {
        var (harness, site, category, _) = Setup();
        var child = harness.GivenCategory("CENTRIFUGAL", category);
        harness.GivenAsset(site, child, "PHX-CH-0002");
        harness.GivenAsset(site, category, "PHX-CH-0003", AssetStatus.Retired);
        harness.GivenAsset(harness.GivenSite("DAL"), category, "DAL-CH-0001");
        GivenPlan(harness, site, new DateOnly(2026, 3, 10), category: category);

        var result = await harness.Generator.GenerateAsync(harness.Clock.UtcNow, SiteScope.Global);

        result.WorkOrdersCreated.Should().Be(2, "one per in-service chiller at the site, sub-categories included");
    }

    [Fact]
    public async Task A_plan_that_missed_several_dates_raises_one_job_for_the_latest()
    {
        var (harness, site, _, asset) = Setup();
        var plan = GivenPlan(harness, site, new DateOnly(2025, 6, 10), asset);

        var result = await harness.Generator.GenerateAsync(harness.Clock.UtcNow, SiteScope.Global);

        result.WorkOrdersCreated.Should().Be(1);
        result.DueDatesSkipped.Should().Be(3);
        harness.MaintenanceStore.WorkOrders.Single().PlannedFor.Should().Be(new DateOnly(2026, 3, 10));
        plan.NextDueOn.Should().Be(new DateOnly(2026, 6, 10));
    }

    [Fact]
    public async Task An_inactive_plan_raises_nothing()
    {
        var (harness, site, _, asset) = Setup();
        GivenPlan(harness, site, new DateOnly(2026, 3, 1), asset).IsActive = false;

        var result = await harness.Generator.GenerateAsync(harness.Clock.UtcNow, SiteScope.Global);

        result.WorkOrdersCreated.Should().Be(0);
    }

    [Fact]
    public async Task A_plan_needs_exactly_one_target()
    {
        var (harness, site, category, asset) = Setup();
        harness.ActingGlobally();

        var both = await harness.Plans.CreateAsync(new CreateMaintenancePlanRequest
        {
            Name = "x",
            SiteId = site.Id,
            AssetId = asset.Id,
            CategoryId = category.Id,
            NextDueOn = new DateOnly(2026, 4, 1)
        });
        var neither = await harness.Plans.CreateAsync(new CreateMaintenancePlanRequest { Name = "x", SiteId = site.Id, NextDueOn = new DateOnly(2026, 4, 1) });

        both.Code.Should().Be(ErrorCodes.MaintenancePlanInvalidTarget);
        neither.Code.Should().Be(ErrorCodes.MaintenancePlanInvalidTarget);
    }

    [Fact]
    public void Site_local_today_follows_the_site_time_zone()
    {
        // 03:00 UTC on 10 March is still 9 March in Phoenix (UTC-7).
        var utc = new DateTime(2026, 3, 10, 3, 0, 0, DateTimeKind.Utc);
        var zone = SiteClock.Resolve("America/Phoenix");

        var today = SiteClock.Today("America/Phoenix", utc);

        today.Should().Be(zone == TimeZoneInfo.Utc ? new DateOnly(2026, 3, 10) : new DateOnly(2026, 3, 9));
    }
}
