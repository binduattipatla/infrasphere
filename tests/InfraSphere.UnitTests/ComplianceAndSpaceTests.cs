using FluentAssertions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Compliance;
using InfraSphere.Application.DTOs.Space;
using InfraSphere.Domain.Constants;
using InfraSphere.Domain.Entities;
using InfraSphere.Domain.Enums;

namespace InfraSphere.UnitTests;

/// <summary>An obligation's status, worked out from its record and never typed in.</summary>
public sealed class ComplianceRuleTests
{
    private static readonly DateOnly Today = new(2026, 6, 1);

    [Theory]
    [InlineData("2026-12-01", null, ComplianceStatus.Compliant)]
    [InlineData("2026-06-20", null, ComplianceStatus.DueSoon)]
    [InlineData("2026-05-31", null, ComplianceStatus.Overdue)]
    [InlineData("2026-12-01", AttestationOutcome.Fail, ComplianceStatus.NonCompliant)]
    [InlineData("2026-12-01", AttestationOutcome.PassWithObservations, ComplianceStatus.Compliant)]
    public void Status_follows_the_due_date_and_last_outcome(string nextDue, AttestationOutcome? last, ComplianceStatus expected)
    {
        var obligation = new ComplianceObligation { NextDueOn = DateOnly.Parse(nextDue), LastOutcome = last, IsActive = true };

        obligation.StatusOn(Today).Should().Be(expected);
    }

    [Fact]
    public void A_pass_moves_the_due_date_on_from_when_the_check_was_done()
    {
        var obligation = new ComplianceObligation { IntervalUnit = RecurrenceUnit.Year, IntervalValue = 1, NextDueOn = new DateOnly(2026, 3, 1), IsActive = true };

        // Done three months late: the next one is a year from the check, not from the old due date.
        obligation.RecordOutcome(AttestationOutcome.Pass, new DateOnly(2026, 6, 1));

        obligation.NextDueOn.Should().Be(new DateOnly(2027, 6, 1));
        obligation.StatusOn(Today).Should().Be(ComplianceStatus.Compliant);
    }

    [Fact]
    public void A_fail_leaves_the_due_date_and_marks_it_non_compliant_until_a_pass()
    {
        var obligation = new ComplianceObligation { IntervalUnit = RecurrenceUnit.Month, IntervalValue = 6, NextDueOn = new DateOnly(2026, 6, 10), IsActive = true };

        obligation.RecordOutcome(AttestationOutcome.Fail, new DateOnly(2026, 6, 1));
        obligation.StatusOn(Today).Should().Be(ComplianceStatus.NonCompliant);
        obligation.NextDueOn.Should().Be(new DateOnly(2026, 6, 10));

        obligation.RecordOutcome(AttestationOutcome.Pass, new DateOnly(2026, 6, 5));
        obligation.StatusOn(new DateOnly(2026, 6, 5)).Should().Be(ComplianceStatus.Compliant);
    }

    [Fact]
    public void Back_filling_an_older_check_does_not_roll_the_schedule_backwards()
    {
        var obligation = new ComplianceObligation { IntervalUnit = RecurrenceUnit.Year, IntervalValue = 1, NextDueOn = new DateOnly(2026, 1, 1), IsActive = true };
        obligation.RecordOutcome(AttestationOutcome.Pass, new DateOnly(2026, 5, 1));

        obligation.RecordOutcome(AttestationOutcome.Fail, new DateOnly(2025, 5, 1));

        obligation.LastOutcome.Should().Be(AttestationOutcome.Pass);
        obligation.NextDueOn.Should().Be(new DateOnly(2027, 5, 1));
    }

    [Fact]
    public void Allocations_overlap_when_their_dates_do()
    {
        var open = new SpaceAllocation { StartsOn = new DateOnly(2026, 1, 1) };
        var bounded = new SpaceAllocation { StartsOn = new DateOnly(2026, 1, 1), EndsOn = new DateOnly(2026, 3, 31) };

        open.Overlaps(new DateOnly(2030, 1, 1), null).Should().BeTrue();
        bounded.Overlaps(new DateOnly(2026, 4, 1), null).Should().BeFalse();
        bounded.Overlaps(new DateOnly(2025, 12, 1), new DateOnly(2026, 1, 1)).Should().BeTrue();
    }
}

public sealed class ComplianceServiceTests
{
    private static (AssetTestHarness Harness, Site Site, ComplianceObligation Obligation) Setup()
    {
        var harness = new AssetTestHarness();
        harness.Clock.UtcNow = new DateTime(2026, 6, 1, 9, 0, 0, DateTimeKind.Utc);
        var site = harness.GivenSite("PHX");
        var obligation = new ComplianceObligation
        {
            Id = Guid.NewGuid(),
            Code = "PHX-FIRE",
            Title = "Fire alarm annual inspection",
            Regime = "Fire safety",
            SiteId = site.Id,
            IntervalUnit = RecurrenceUnit.Year,
            IntervalValue = 1,
            NextDueOn = new DateOnly(2026, 6, 15),
            IsActive = true
        };
        harness.ComplianceStore.Obligations.Add(obligation);
        return (harness, site, obligation);
    }

    [Fact]
    public async Task Recording_a_pass_needs_evidence_and_moves_the_schedule()
    {
        var (harness, site, obligation) = Setup();
        harness.ActingAsRole(SystemRoles.ComplianceOfficer, site);

        var result = await harness.Compliance.AttestAsync(obligation.Id, new RecordAttestationRequest
        {
            PerformedOn = new DateOnly(2026, 5, 30),
            Outcome = AttestationOutcome.Pass,
            EvidenceReference = "CERT-2026-0412"
        });

        result.Value!.Status.Should().Be(ComplianceStatus.Compliant);
        result.Value.NextDueOn.Should().Be(new DateOnly(2027, 5, 30));
        harness.ComplianceStore.Attestations.Should().ContainSingle();
        harness.Audited(AuditEvents.ObligationAttested).Should().BeTrue();
    }

    [Fact]
    public async Task A_check_cannot_be_recorded_before_it_happens()
    {
        var (harness, site, obligation) = Setup();
        harness.ActingAsRole(SystemRoles.ComplianceOfficer, site);

        var result = await harness.Compliance.AttestAsync(obligation.Id, new RecordAttestationRequest
        {
            PerformedOn = new DateOnly(2026, 6, 2),
            Outcome = AttestationOutcome.Pass,
            EvidenceReference = "X"
        });

        result.Code.Should().Be(ErrorCodes.AttestationInFuture);
    }

    [Fact]
    public async Task A_failure_can_raise_a_corrective_work_order_for_someone_who_may_raise_work()
    {
        var (harness, site, obligation) = Setup();
        harness.ActingAsRole(SystemRoles.FacilityManager);

        var result = await harness.Compliance.AttestAsync(obligation.Id, new RecordAttestationRequest
        {
            PerformedOn = new DateOnly(2026, 6, 1),
            Outcome = AttestationOutcome.Fail,
            EvidenceReference = "RPT-88",
            RaiseWorkOrder = true
        });

        result.Value!.Status.Should().Be(ComplianceStatus.NonCompliant);
        var workOrder = harness.MaintenanceStore.WorkOrders.Single();
        workOrder.Type.Should().Be(WorkOrderType.Corrective);
        workOrder.SiteId.Should().Be(site.Id);
        harness.ComplianceStore.Attestations.Single().WorkOrderId.Should().Be(workOrder.Id);
    }

    [Fact]
    public async Task A_compliance_officer_cannot_raise_work_from_a_failure()
    {
        var (harness, site, obligation) = Setup();
        harness.ActingAsRole(SystemRoles.ComplianceOfficer, site);

        var result = await harness.Compliance.AttestAsync(obligation.Id, new RecordAttestationRequest
        {
            PerformedOn = new DateOnly(2026, 6, 1),
            Outcome = AttestationOutcome.Fail,
            EvidenceReference = "RPT-88",
            RaiseWorkOrder = true
        });

        result.Code.Should().Be(ErrorCodes.PermissionDenied);
        harness.ComplianceStore.Attestations.Should().BeEmpty("nothing is recorded when the call is refused");
    }

    [Fact]
    public async Task Obligations_at_another_site_are_invisible()
    {
        var (harness, _, obligation) = Setup();
        harness.ActingAsRole(SystemRoles.ComplianceOfficer, harness.GivenSite("DAL"));

        (await harness.Compliance.GetByIdAsync(obligation.Id)).Code.Should().Be(ErrorCodes.ObligationNotFound);
        (await harness.Compliance.SearchAsync(new ObligationSearchQuery())).Value!.TotalCount.Should().Be(0);
    }

    [Fact]
    public async Task Obligation_codes_are_unique()
    {
        var (harness, site, _) = Setup();
        harness.ActingAsRole(SystemRoles.ComplianceOfficer, site);

        var result = await harness.Compliance.CreateAsync(new CreateObligationRequest
        {
            Code = "phx-fire",
            Title = "Again",
            Regime = "Fire safety",
            SiteId = site.Id,
            NextDueOn = new DateOnly(2027, 1, 1)
        });

        result.Code.Should().Be(ErrorCodes.ObligationCodeAlreadyInUse);
    }
}

public sealed class SpaceServiceTests
{
    private static (AssetTestHarness Harness, Site Site, Location Floor) Setup()
    {
        var harness = new AssetTestHarness();
        var site = harness.GivenSite("PHX");
        var floor = harness.GivenLocation(site, "B1-02");
        harness.ActingAsRole(SystemRoles.FacilityManager);
        return (harness, site, floor);
    }

    private static async Task<WorkspaceResponse> Desk(AssetTestHarness harness, Site site, Location floor, string code = "D001", int capacity = 1)
    {
        var result = await harness.Space.CreateWorkspaceAsync(new CreateWorkspaceRequest
        {
            SiteId = site.Id,
            LocationId = floor.Id,
            Code = code,
            Name = code,
            Type = capacity == 1 ? WorkspaceType.Desk : WorkspaceType.Office,
            Capacity = capacity
        });

        result.Succeeded.Should().BeTrue(result.Message);
        return result.Value!;
    }

    [Fact]
    public async Task A_desk_cannot_be_given_to_two_people_at_once()
    {
        var (harness, site, floor) = Setup();
        var desk = await Desk(harness, site, floor);

        var first = await harness.Space.AllocateAsync(desk.Id, new AllocateWorkspaceRequest { Team = "Finance", StartsOn = new DateOnly(2026, 1, 1) });
        var second = await harness.Space.AllocateAsync(desk.Id, new AllocateWorkspaceRequest { Team = "Legal", StartsOn = new DateOnly(2026, 2, 1) });

        first.Succeeded.Should().BeTrue();
        second.Code.Should().Be(ErrorCodes.WorkspaceFull);
        harness.Audited(AuditEvents.WorkspaceAllocated).Should().BeTrue();
    }

    [Fact]
    public async Task An_office_takes_as_many_allocations_as_it_seats()
    {
        var (harness, site, floor) = Setup();
        var office = await Desk(harness, site, floor, "O100", capacity: 2);

        (await harness.Space.AllocateAsync(office.Id, new AllocateWorkspaceRequest { Team = "A", StartsOn = new DateOnly(2026, 1, 1) })).Succeeded.Should().BeTrue();
        (await harness.Space.AllocateAsync(office.Id, new AllocateWorkspaceRequest { Team = "B", StartsOn = new DateOnly(2026, 1, 1) })).Succeeded.Should().BeTrue();
        (await harness.Space.AllocateAsync(office.Id, new AllocateWorkspaceRequest { Team = "C", StartsOn = new DateOnly(2026, 1, 1) })).Code.Should().Be(ErrorCodes.WorkspaceFull);
    }

    [Fact]
    public async Task Ending_an_allocation_frees_the_desk_from_the_next_day()
    {
        var (harness, site, floor) = Setup();
        var desk = await Desk(harness, site, floor);
        var allocated = await harness.Space.AllocateAsync(desk.Id, new AllocateWorkspaceRequest { Team = "Finance", StartsOn = new DateOnly(2026, 1, 1) });
        var allocationId = harness.ComplianceStore.Allocations.Single().Id;

        await harness.Space.EndAllocationAsync(desk.Id, allocationId, new EndAllocationRequest { EndsOn = new DateOnly(2026, 3, 31) });
        var next = await harness.Space.AllocateAsync(desk.Id, new AllocateWorkspaceRequest { Team = "Legal", StartsOn = new DateOnly(2026, 4, 1) });

        allocated.Succeeded.Should().BeTrue();
        next.Succeeded.Should().BeTrue();
    }

    [Fact]
    public async Task An_allocation_needs_a_holder()
    {
        var (harness, site, floor) = Setup();
        var desk = await Desk(harness, site, floor);

        var result = await harness.Space.AllocateAsync(desk.Id, new AllocateWorkspaceRequest { StartsOn = new DateOnly(2026, 1, 1) });

        result.Code.Should().Be(ErrorCodes.AllocationHolderRequired);
    }

    [Fact]
    public async Task A_workspace_must_be_in_a_location_at_its_own_site()
    {
        var (harness, site, _) = Setup();
        var elsewhere = harness.GivenLocation(harness.GivenSite("DAL"), "B9");

        var result = await harness.Space.CreateWorkspaceAsync(new CreateWorkspaceRequest
        {
            SiteId = site.Id,
            LocationId = elsewhere.Id,
            Code = "D1",
            Name = "D1"
        });

        result.Code.Should().Be(ErrorCodes.LocationInOtherSite);
    }

    [Fact]
    public async Task The_same_reading_is_not_counted_twice()
    {
        var (harness, _, floor) = Setup();
        var at = harness.Clock.UtcNow.AddHours(-1);

        var first = await harness.Space.RecordOccupancyAsync(new RecordOccupancyRequest { LocationId = floor.Id, ObservedAtUtc = at, Occupants = 40 });
        var again = await harness.Space.RecordOccupancyAsync(new RecordOccupancyRequest { LocationId = floor.Id, ObservedAtUtc = at, Occupants = 40 });

        first.Succeeded.Should().BeTrue();
        again.Code.Should().Be(ErrorCodes.DuplicateReading);
    }
}
