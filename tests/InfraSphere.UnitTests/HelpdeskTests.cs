using FluentAssertions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Helpdesk;
using InfraSphere.Application.DTOs.Maintenance;
using InfraSphere.Domain.Constants;
using InfraSphere.Domain.Entities;
using InfraSphere.Domain.Enums;

namespace InfraSphere.UnitTests;

/// <summary>The SLA clock, as arithmetic on the entity.</summary>
public sealed class SlaClockTests
{
    private static readonly DateTime Raised = new(2026, 3, 2, 9, 0, 0, DateTimeKind.Utc);

    private static ServiceRequest Ticket(int response = 60, int resolution = 480)
    {
        var ticket = new ServiceRequest();
        ticket.SetTargets(Raised, response, resolution);
        return ticket;
    }

    [Fact]
    public void Waiting_on_the_requester_does_not_count_against_resolution()
    {
        var ticket = Ticket();
        ticket.Apply(ServiceRequestAction.Start, Raised.AddMinutes(30));
        ticket.Apply(ServiceRequestAction.AwaitRequester, Raised.AddHours(2));
        ticket.Apply(ServiceRequestAction.Resume, Raised.AddHours(26));

        ticket.PausedMinutes.Should().Be(24 * 60);
        ticket.ElapsedActiveMinutes(Raised.AddHours(27)).Should().Be(3 * 60);
        ticket.ResolutionDueAtUtc.Should().Be(Raised.AddMinutes(480 + 24 * 60));
        ticket.IsResolutionBreached(Raised.AddHours(27)).Should().BeFalse();
    }

    [Fact]
    public void A_running_pause_keeps_moving_the_deadline()
    {
        var ticket = Ticket();
        ticket.Apply(ServiceRequestAction.Start, Raised);
        ticket.Apply(ServiceRequestAction.AwaitParts, Raised.AddHours(1));

        ticket.IsPaused.Should().BeTrue();
        ticket.CurrentResolutionDueAtUtc(Raised.AddHours(11)).Should().Be(Raised.AddMinutes(480 + 600));
        ticket.ElapsedActiveMinutes(Raised.AddHours(11)).Should().Be(60, "the clock stopped when the pause began");
    }

    [Fact]
    public void Picking_a_ticket_up_is_the_first_response()
    {
        var ticket = Ticket(response: 60);
        ticket.Apply(ServiceRequestAction.Assign, Raised.AddMinutes(90));

        ticket.FirstRespondedAtUtc.Should().Be(Raised.AddMinutes(90));
        ticket.IsResponseBreached(Raised.AddMinutes(95)).Should().BeTrue();
    }

    [Fact]
    public void A_ticket_with_no_policy_never_breaches()
    {
        var ticket = new ServiceRequest();
        ticket.SetTargets(Raised, null, null);

        ticket.IsResolutionBreached(Raised.AddYears(1)).Should().BeFalse();
        ticket.IsResponseBreached(Raised.AddYears(1)).Should().BeFalse();
    }

    [Fact]
    public void Resolved_tickets_stop_the_clock()
    {
        var ticket = Ticket(resolution: 120);
        ticket.Apply(ServiceRequestAction.Start, Raised);
        ticket.Apply(ServiceRequestAction.Resolve, Raised.AddMinutes(100), "Fixed");

        ticket.IsResolutionBreached(Raised.AddDays(3)).Should().BeFalse();
        ticket.ElapsedActiveMinutes(Raised.AddDays(3)).Should().Be(100);
    }

    [Fact]
    public void A_ticket_can_be_rated_once_after_resolution()
    {
        var ticket = Ticket();
        var early = () => ticket.Rate(5, null);
        early.Should().Throw<Domain.Common.DomainException>();

        ticket.Apply(ServiceRequestAction.Resolve, Raised.AddHours(1), "Done");
        ticket.Rate(4, "Quick");

        ticket.SatisfactionRating.Should().Be(4);
        var twice = () => ticket.Rate(1, null);
        twice.Should().Throw<Domain.Common.DomainException>();
    }
}

/// <summary>Who sees which ticket, and who may make which move.</summary>
public sealed class ServiceRequestServiceTests
{
    private sealed record World(AssetTestHarness Harness, Site Site, RequestCategory Category, User Requester, User Agent);

    private static World Setup()
    {
        var harness = new AssetTestHarness();
        var site = harness.GivenSite("PHX");
        var category = harness.GivenRequestCategory("HVAC", WorkOrderPriority.High);
        harness.GivenSlaPolicy(WorkOrderPriority.High, 60, 480);
        var agent = harness.GivenUserWithRole(SystemRoles.HelpdeskAgent, site);
        var requester = harness.ActingAsRole(SystemRoles.Requester);
        return new World(harness, site, category, requester, agent);
    }

    private static async Task<ServiceRequestDetailResponse> Raise(World w, WorkOrderPriority? priority = null)
    {
        var result = await w.Harness.Helpdesk.CreateAsync(new CreateServiceRequestRequest
        {
            Title = "Too hot in room 214",
            SiteId = w.Site.Id,
            CategoryId = w.Category.Id,
            Priority = priority
        });

        result.Succeeded.Should().BeTrue(result.Message);
        return result.Value!;
    }

    private static Task<Result<ServiceRequestDetailResponse>> Do(World w, Guid id, ServiceRequestAction action, string? notes = null, Guid? assignee = null) =>
        w.Harness.Helpdesk.ApplyAsync(id, action, new ServiceRequestActionRequest { Notes = notes, AssigneeUserId = assignee });

    [Fact]
    public async Task A_requester_can_raise_a_ticket_at_a_site_they_are_not_assigned_to()
    {
        var w = Setup();

        var ticket = await Raise(w, priority: WorkOrderPriority.Low);

        ticket.Status.Should().Be(ServiceRequestStatus.New);
        ticket.Reference.Should().Be("SR-000001");
        ticket.Priority.Should().Be(WorkOrderPriority.High, "a requester cannot choose their own urgency; the category does");
        ticket.ResolutionTargetMinutes.Should().Be(480);
    }

    [Fact]
    public async Task Requesters_see_their_own_tickets_and_nobody_elses()
    {
        var w = Setup();
        var mine = await Raise(w);
        var someoneElse = w.Harness.ActingAsRole(SystemRoles.Requester);
        var theirs = await Raise(w);
        w.Harness.ActAs(w.Requester);

        var list = await w.Harness.Helpdesk.SearchAsync(new ServiceRequestSearchQuery());
        var other = await w.Harness.Helpdesk.GetByIdAsync(theirs.Id);

        list.Value!.Items.Select(i => i.Id).Should().Equal(mine.Id);
        other.Code.Should().Be(ErrorCodes.ServiceRequestNotFound);
        someoneElse.Should().NotBeNull();
    }

    [Fact]
    public async Task The_helpdesk_sees_tickets_at_its_sites()
    {
        var w = Setup();
        var ticket = await Raise(w);

        w.Harness.ActAs(w.Agent);
        var list = await w.Harness.Helpdesk.SearchAsync(new ServiceRequestSearchQuery());

        list.Value!.Items.Select(i => i.Id).Should().Contain(ticket.Id);
    }

    [Fact]
    public async Task Internal_notes_are_hidden_from_the_requester_and_refused_from_them()
    {
        var w = Setup();
        var ticket = await Raise(w);

        var refused = await w.Harness.Helpdesk.AddCommentAsync(ticket.Id, new AddRequestCommentRequest { Body = "secret", IsInternal = true });
        refused.Code.Should().Be(ErrorCodes.InternalCommentNotAllowed);

        w.Harness.ActAs(w.Agent);
        await w.Harness.Helpdesk.AddCommentAsync(ticket.Id, new AddRequestCommentRequest { Body = "Check the AHU first", IsInternal = true });
        await w.Harness.Helpdesk.AddCommentAsync(ticket.Id, new AddRequestCommentRequest { Body = "We are on it" });

        w.Harness.ActAs(w.Requester);
        var asRequester = await w.Harness.Helpdesk.GetByIdAsync(ticket.Id);

        asRequester.Value!.Comments.Select(c => c.Body).Should().Equal("We are on it");
        asRequester.Value.FirstRespondedAtUtc.Should().NotBeNull("a public reply from the helpdesk is a response");
    }

    [Fact]
    public async Task A_reply_from_the_requester_restarts_a_paused_clock()
    {
        var w = Setup();
        var ticket = await Raise(w);
        w.Harness.ActAs(w.Agent);
        await Do(w, ticket.Id, ServiceRequestAction.Start);
        await Do(w, ticket.Id, ServiceRequestAction.AwaitRequester, "Which room exactly?");

        w.Harness.Clock.Advance(TimeSpan.FromHours(3));
        w.Harness.ActAs(w.Requester);
        var replied = await w.Harness.Helpdesk.AddCommentAsync(ticket.Id, new AddRequestCommentRequest { Body = "Room 214, by the window" });

        replied.Value!.Status.Should().Be(ServiceRequestStatus.InProgress);
        replied.Value.PausedMinutes.Should().Be(180);
    }

    [Fact]
    public async Task Resolving_needs_notes_the_requester_can_read()
    {
        var w = Setup();
        var ticket = await Raise(w);
        w.Harness.ActAs(w.Agent);

        var silent = await Do(w, ticket.Id, ServiceRequestAction.Resolve);
        var resolved = await Do(w, ticket.Id, ServiceRequestAction.Resolve, "Thermostat reset");

        silent.Code.Should().Be(ErrorCodes.ReasonRequired);
        resolved.Value!.Status.Should().Be(ServiceRequestStatus.Resolved);
        resolved.Value.ResolutionNotes.Should().Be("Thermostat reset");
    }

    [Fact]
    public async Task A_requester_cannot_work_a_ticket_but_can_close_reopen_and_rate_it()
    {
        var w = Setup();
        var ticket = await Raise(w);

        (await Do(w, ticket.Id, ServiceRequestAction.Start)).Code.Should().Be(ErrorCodes.ServiceRequestNotAssignee);

        w.Harness.ActAs(w.Agent);
        await Do(w, ticket.Id, ServiceRequestAction.Resolve, "Fixed");

        w.Harness.ActAs(w.Requester);
        (await Do(w, ticket.Id, ServiceRequestAction.Reopen, "Still hot")).Value!.Status.Should().Be(ServiceRequestStatus.InProgress);

        w.Harness.ActAs(w.Agent);
        await Do(w, ticket.Id, ServiceRequestAction.Resolve, "Replaced the sensor");

        w.Harness.ActAs(w.Requester);
        var rated = await w.Harness.Helpdesk.RateAsync(ticket.Id, new RateServiceRequestRequest { Rating = 5 });
        rated.Value!.SatisfactionRating.Should().Be(5);
        (await Do(w, ticket.Id, ServiceRequestAction.Close)).Value!.Status.Should().Be(ServiceRequestStatus.Closed);
    }

    [Fact]
    public async Task A_requester_can_withdraw_a_ticket_only_before_work_starts()
    {
        var w = Setup();
        var untouched = await Raise(w);
        var started = await Raise(w);
        w.Harness.ActAs(w.Agent);
        await Do(w, started.Id, ServiceRequestAction.Start);
        w.Harness.ActAs(w.Requester);

        (await Do(w, untouched.Id, ServiceRequestAction.Cancel)).Value!.Status.Should().Be(ServiceRequestStatus.Cancelled);
        (await Do(w, started.Id, ServiceRequestAction.Cancel)).Status.Should().Be(ResultStatus.Forbidden);
    }

    [Fact]
    public async Task Tickets_go_only_to_people_who_resolve_at_that_site()
    {
        var w = Setup();
        var ticket = await Raise(w);
        var technician = w.Harness.GivenUserWithRole(SystemRoles.Technician, w.Site);
        w.Harness.ActAs(w.Agent);

        (await Do(w, ticket.Id, ServiceRequestAction.Assign, assignee: technician.Id)).Code.Should().Be(ErrorCodes.ServiceRequestInvalidAssignee);
        (await Do(w, ticket.Id, ServiceRequestAction.Assign, assignee: w.Agent.Id)).Value!.AssignedToUserId.Should().Be(w.Agent.Id);
    }

    [Fact]
    public async Task Escalating_raises_a_work_order_and_completing_it_resolves_the_ticket()
    {
        var w = Setup();
        var ticket = await Raise(w);

        var dispatcher = w.Harness.GivenUserWithRole(SystemRoles.FacilityManager);
        w.Harness.ActAs(dispatcher);
        var escalated = await w.Harness.Helpdesk.EscalateAsync(ticket.Id, new EscalateServiceRequestRequest());

        escalated.Value!.WorkOrderId.Should().NotBeNull();
        escalated.Value.Status.Should().Be(ServiceRequestStatus.InProgress);
        (await w.Harness.Helpdesk.EscalateAsync(ticket.Id, new EscalateServiceRequestRequest())).Code.Should().Be(ErrorCodes.ServiceRequestAlreadyEscalated);

        var workOrderId = escalated.Value.WorkOrderId!.Value;
        var technician = w.Harness.GivenUserWithRole(SystemRoles.Technician, w.Site);
        await w.Harness.WorkOrders.ApplyAsync(workOrderId, WorkOrderAction.Assign, new WorkOrderActionRequest { AssigneeUserId = technician.Id });
        w.Harness.ActAs(technician);
        await w.Harness.WorkOrders.ApplyAsync(workOrderId, WorkOrderAction.Start, new WorkOrderActionRequest());
        await w.Harness.WorkOrders.ApplyAsync(workOrderId, WorkOrderAction.Complete, new WorkOrderActionRequest { Notes = "Fan belt replaced" });

        var resolved = w.Harness.HelpdeskStore.Requests.Single();
        resolved.Status.Should().Be(ServiceRequestStatus.Resolved);
        resolved.ResolutionNotes.Should().Contain("WO-000001").And.Contain("Fan belt replaced");
        w.Harness.Audited(AuditEvents.ServiceRequestEscalated).Should().BeTrue();
    }

    [Fact]
    public async Task A_requester_cannot_escalate_their_own_ticket()
    {
        // The ticket is theirs, so it is found — and then refused: escalating commits
        // maintenance effort, which needs helpdesk.assign and maintenance.create.
        var w = Setup();
        var ticket = await Raise(w);

        var result = await w.Harness.Helpdesk.EscalateAsync(ticket.Id, new EscalateServiceRequestRequest());

        result.Status.Should().Be(ResultStatus.Forbidden);
        result.Code.Should().Be(ErrorCodes.PermissionDenied);
        w.Harness.MaintenanceStore.WorkOrders.Should().BeEmpty();
    }

    [Fact]
    public async Task Resolved_tickets_close_themselves_after_the_window()
    {
        var w = Setup();
        var ticket = await Raise(w);
        w.Harness.ActAs(w.Agent);
        await Do(w, ticket.Id, ServiceRequestAction.Resolve, "Done");

        w.Harness.Clock.Advance(TimeSpan.FromDays(6));
        var closed = await w.Harness.HelpdeskHousekeeping.CloseResolvedAsync(w.Harness.Clock.UtcNow);

        closed.Should().Be(1);
        w.Harness.HelpdeskStore.Requests.Single().Status.Should().Be(ServiceRequestStatus.Closed);
    }

    [Fact]
    public async Task A_category_policy_beats_the_estate_wide_default()
    {
        var w = Setup();
        w.Harness.GivenSlaPolicy(WorkOrderPriority.High, 15, 120, w.Category);

        var ticket = await Raise(w);

        ticket.ResponseTargetMinutes.Should().Be(15);
        ticket.ResolutionTargetMinutes.Should().Be(120);
    }

    [Fact]
    public async Task Only_one_policy_per_category_and_priority()
    {
        var w = Setup();

        var duplicate = await w.Harness.HelpdeskConfiguration.CreatePolicyAsync(new SlaPolicyRequest { Priority = WorkOrderPriority.High, ResponseMinutes = 30, ResolutionMinutes = 60 });

        duplicate.Code.Should().Be(ErrorCodes.SlaPolicyAlreadyExists);
    }
}
