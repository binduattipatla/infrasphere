using FluentAssertions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Maintenance;
using InfraSphere.Application.DTOs.Vendors;
using InfraSphere.Domain.Constants;
using InfraSphere.Domain.Entities;
using InfraSphere.Domain.Enums;

namespace InfraSphere.UnitTests;

/// <summary>Vendors: who may take work, who may see what, and how contracts and SLAs reach the job.</summary>
public sealed class VendorTests
{
    private static readonly DateOnly Today = new(2026, 1, 1);

    [Fact]
    public void Only_an_active_insured_vendor_can_take_work()
    {
        new Vendor { Name = "A", Status = VendorStatus.Active, InsuranceExpiresOn = Today.AddDays(10) }.CanTakeWork(Today).Should().BeNull();
        new Vendor { Name = "A", Status = VendorStatus.Prospective, InsuranceExpiresOn = Today.AddDays(10) }.CanTakeWork(Today).Should().Contain("prospective");
        new Vendor { Name = "A", Status = VendorStatus.Active }.CanTakeWork(Today).Should().Contain("no insurance");
        new Vendor { Name = "A", Status = VendorStatus.Active, InsuranceExpiresOn = Today.AddDays(-1) }.CanTakeWork(Today).Should().Contain("lapsed");
    }

    [Theory]
    [InlineData("2025-12-01", "2026-12-31", null, ContractStatus.Active)]
    [InlineData("2026-02-01", "2026-12-31", null, ContractStatus.Upcoming)]
    [InlineData("2025-01-01", "2025-12-31", null, ContractStatus.Expired)]
    [InlineData("2025-12-01", "2026-12-31", "2025-12-15", ContractStatus.Terminated)]
    public void A_contracts_status_follows_its_dates(string starts, string ends, string? terminated, ContractStatus expected)
    {
        var contract = new Contract
        {
            StartsOn = DateOnly.Parse(starts),
            EndsOn = DateOnly.Parse(ends),
            TerminatedAtUtc = terminated is null ? null : DateTime.Parse(terminated).ToUniversalTime()
        };

        contract.StatusOn(Today).Should().Be(expected);
    }

    [Fact]
    public void Renewal_is_due_inside_the_notice_period()
    {
        var contract = new Contract { StartsOn = new DateOnly(2025, 1, 1), EndsOn = new DateOnly(2026, 2, 15), RenewalNoticeDays = 60 };

        contract.RenewalDue(Today).Should().BeTrue();
        contract.RenewalDue(new DateOnly(2025, 6, 1)).Should().BeFalse();
    }

    [Fact]
    public async Task A_new_vendor_starts_as_prospective_with_an_upper_case_code()
    {
        var harness = new AssetTestHarness();
        harness.ActingAsRole(SystemRoles.VendorCoordinator);

        var result = await harness.VendorsService.CreateAsync(new CreateVendorRequest { Code = "arctic", Name = "Arctic Cooling" });

        result.Value!.Code.Should().Be("ARCTIC");
        result.Value.Status.Should().Be(VendorStatus.Prospective);
        result.Value.CanTakeWork.Should().BeFalse();
        harness.Audited(AuditEvents.VendorCreated).Should().BeTrue();
    }

    [Fact]
    public async Task An_account_can_be_linked_to_one_vendor_only()
    {
        var harness = new AssetTestHarness();
        var first = harness.GivenVendor("ONE");
        var second = harness.GivenVendor("TWO");
        var account = harness.GivenUserWithRole(SystemRoles.VendorUser);
        harness.ActingAsRole(SystemRoles.VendorCoordinator);

        var linked = await harness.VendorsService.AddContactAsync(first.Id, new VendorContactRequest { Name = "Pat", UserId = account.Id });
        var again = await harness.VendorsService.AddContactAsync(second.Id, new VendorContactRequest { Name = "Pat", UserId = account.Id });

        linked.Succeeded.Should().BeTrue();
        again.Code.Should().Be(ErrorCodes.AccountLinkedToAnotherVendor);
        harness.Audited(AuditEvents.VendorContactLinked).Should().BeTrue();
    }

    [Fact]
    public async Task Only_one_contact_is_primary()
    {
        var harness = new AssetTestHarness();
        var vendor = harness.GivenVendor("ONE");
        harness.ActingAsRole(SystemRoles.VendorCoordinator);

        await harness.VendorsService.AddContactAsync(vendor.Id, new VendorContactRequest { Name = "Pat", IsPrimary = true });
        var result = await harness.VendorsService.AddContactAsync(vendor.Id, new VendorContactRequest { Name = "Sam", IsPrimary = true });

        result.Value!.Contacts.Where(c => c.IsPrimary).Select(c => c.Name).Should().Equal("Sam");
    }

    [Fact]
    public async Task A_vendor_user_sees_only_their_own_vendor()
    {
        var harness = new AssetTestHarness();
        var theirs = harness.GivenVendor("ONE");
        var other = harness.GivenVendor("TWO");
        var account = harness.GivenUserWithRole(SystemRoles.VendorUser);
        theirs.Contacts.Add(new VendorContact { Id = Guid.NewGuid(), VendorId = theirs.Id, Name = "Pat", UserId = account.Id });
        harness.ActAs(account);

        var list = await harness.VendorsService.SearchAsync(new VendorSearchQuery());
        var otherDetail = await harness.VendorsService.GetByIdAsync(other.Id);

        list.Value!.Items.Select(v => v.Id).Should().Equal(theirs.Id);
        otherDetail.Code.Should().Be(ErrorCodes.VendorNotFound);
    }

    [Fact]
    public async Task A_contract_cannot_end_before_it_starts_or_repeat_a_priority()
    {
        var harness = new AssetTestHarness();
        var vendor = harness.GivenVendor("ONE");
        harness.ActingAsRole(SystemRoles.VendorCoordinator);

        var backwards = await harness.VendorsService.CreateContractAsync(vendor.Id, new CreateContractRequest
        {
            Reference = "C-1",
            Title = "HVAC",
            StartsOn = Today,
            EndsOn = Today.AddDays(-1)
        });
        var duplicate = await harness.VendorsService.CreateContractAsync(vendor.Id, new CreateContractRequest
        {
            Reference = "C-2",
            Title = "HVAC",
            StartsOn = Today,
            EndsOn = Today.AddYears(1),
            ServiceLevels = new[]
            {
                new ServiceLevelRequest { Priority = WorkOrderPriority.High, ResponseMinutes = 60, ResolutionMinutes = 240 },
                new ServiceLevelRequest { Priority = WorkOrderPriority.High, ResponseMinutes = 30, ResolutionMinutes = 120 }
            }
        });

        backwards.Code.Should().Be(ErrorCodes.InvalidDateRange);
        duplicate.Code.Should().Be(ErrorCodes.DuplicateServiceLevel);
    }

    [Fact]
    public async Task A_terminated_contract_cannot_be_changed()
    {
        var harness = new AssetTestHarness();
        var vendor = harness.GivenVendor("ONE");
        harness.ActingAsRole(SystemRoles.VendorCoordinator);
        var created = await harness.VendorsService.CreateContractAsync(vendor.Id, new CreateContractRequest
        {
            Reference = "C-1",
            Title = "HVAC",
            StartsOn = Today,
            EndsOn = Today.AddYears(1)
        });

        var terminated = await harness.VendorsService.TerminateContractAsync(created.Value!.Id, new TerminateContractRequest { Reason = "Poor performance" });
        var edit = await harness.VendorsService.UpdateContractAsync(created.Value.Id, new UpdateContractRequest { Title = "x", StartsOn = Today, EndsOn = Today.AddYears(1) });

        terminated.Value!.Status.Should().Be(ContractStatus.Terminated);
        edit.Code.Should().Be(ErrorCodes.ContractAlreadyTerminated);
        harness.Audited(AuditEvents.ContractTerminated).Should().BeTrue();
    }

    [Fact]
    public async Task An_evaluation_records_the_work_order_evidence_beside_the_scores()
    {
        var harness = new AssetTestHarness();
        var vendor = harness.GivenVendor("ONE");
        var site = harness.GivenSite("PHX");
        harness.Clock.UtcNow = new DateTime(2026, 2, 10, 9, 0, 0, DateTimeKind.Utc);

        AddCompleted(harness, vendor, site, due: harness.Clock.UtcNow.AddHours(1));
        AddCompleted(harness, vendor, site, due: harness.Clock.UtcNow.AddHours(-5));
        harness.ActingAsRole(SystemRoles.VendorCoordinator);

        var result = await harness.VendorsService.EvaluateAsync(vendor.Id, new CreateVendorEvaluationRequest
        {
            PeriodStart = new DateOnly(2026, 2, 1),
            PeriodEnd = new DateOnly(2026, 2, 28),
            QualityScore = 4,
            TimelinessScore = 3,
            CostScore = 5,
            SafetyScore = 4
        });

        result.Value!.OverallScore.Should().Be(4m);
        result.Value.WorkOrdersCompleted.Should().Be(2);
        result.Value.WorkOrdersOnTime.Should().Be(1);
    }

    [Fact]
    public async Task Work_cannot_go_to_a_vendor_whose_insurance_has_lapsed()
    {
        var harness = new AssetTestHarness();
        var site = harness.GivenSite("PHX");
        var lapsed = harness.GivenVendor("LAPSED", insuredUntil: DateOnly.FromDateTime(harness.Clock.UtcNow).AddDays(-1));
        harness.ActingAsRole(SystemRoles.MaintenanceSupervisor, site);
        var workOrder = await harness.WorkOrdersWithVendors.CreateAsync(new CreateWorkOrderRequest { Title = "x", SiteId = site.Id });

        var result = await harness.WorkOrdersWithVendors.ApplyAsync(workOrder.Value!.Id, WorkOrderAction.Assign, new WorkOrderActionRequest { VendorId = lapsed.Id });

        result.Code.Should().Be(ErrorCodes.VendorNotAssignable);
        result.Errors.Should().ContainKey("vendorId");
    }

    [Fact]
    public async Task Assigning_a_vendor_under_contract_sets_the_due_date_from_the_SLA()
    {
        var harness = new AssetTestHarness();
        var site = harness.GivenSite("PHX");
        var vendor = harness.GivenVendor("ARCTIC");
        var today = DateOnly.FromDateTime(harness.Clock.UtcNow);
        var contract = new Contract { Id = Guid.NewGuid(), VendorId = vendor.Id, Reference = "C-77", Title = "HVAC", StartsOn = today.AddDays(-1), EndsOn = today.AddYears(1) };
        contract.ServiceLevels.Add(new ServiceLevelAgreement { Id = Guid.NewGuid(), ContractId = contract.Id, Priority = WorkOrderPriority.High, ResponseMinutes = 60, ResolutionMinutes = 480 });
        vendor.Contracts.Add(contract);
        harness.ActingAsRole(SystemRoles.MaintenanceSupervisor, site);

        var workOrder = await harness.WorkOrdersWithVendors.CreateAsync(new CreateWorkOrderRequest { Title = "x", SiteId = site.Id, Priority = WorkOrderPriority.High });
        var assigned = await harness.WorkOrdersWithVendors.ApplyAsync(workOrder.Value!.Id, WorkOrderAction.Assign, new WorkOrderActionRequest { VendorId = vendor.Id });

        assigned.Value!.AssignedVendorId.Should().Be(vendor.Id);
        assigned.Value.DueAtUtc.Should().Be(harness.Clock.UtcNow.AddMinutes(480));
        assigned.Value.Logs.Should().Contain(l => l.Notes != null && l.Notes.Contains("C-77"));
    }

    [Fact]
    public async Task A_vendor_user_linked_through_a_contact_works_their_companys_job()
    {
        var harness = new AssetTestHarness();
        var site = harness.GivenSite("PHX");
        var vendor = harness.GivenVendor("ARCTIC");
        var account = harness.GivenUserWithRole(SystemRoles.VendorUser);
        vendor.Contacts.Add(new VendorContact { Id = Guid.NewGuid(), VendorId = vendor.Id, Name = "Pat", UserId = account.Id });
        harness.ActingAsRole(SystemRoles.MaintenanceSupervisor, site);
        var workOrder = await harness.WorkOrdersWithVendors.CreateAsync(new CreateWorkOrderRequest { Title = "x", SiteId = site.Id });
        await harness.WorkOrdersWithVendors.ApplyAsync(workOrder.Value!.Id, WorkOrderAction.Assign, new WorkOrderActionRequest { VendorId = vendor.Id });

        harness.ActAs(account);
        var started = await harness.WorkOrdersWithVendors.ApplyAsync(workOrder.Value.Id, WorkOrderAction.Start, new WorkOrderActionRequest());

        started.Value!.Status.Should().Be(WorkOrderStatus.InProgress);
    }

    private static void AddCompleted(AssetTestHarness harness, Vendor vendor, Site site, DateTime due)
    {
        var workOrder = new WorkOrder { Id = Guid.NewGuid(), SiteId = site.Id, Title = "Job", AssignedVendorId = vendor.Id, DueAtUtc = due };
        workOrder.Apply(WorkOrderAction.Assign, harness.Clock.UtcNow.AddHours(-8), null);
        workOrder.Apply(WorkOrderAction.Start, harness.Clock.UtcNow.AddHours(-7), null);
        workOrder.Apply(WorkOrderAction.Complete, harness.Clock.UtcNow, null);
        harness.MaintenanceStore.WorkOrders.Add(workOrder);
    }
}
