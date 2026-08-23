using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Assets;
using InfraSphere.Application.DTOs.Maintenance;
using InfraSphere.Application.DTOs.Users;
using InfraSphere.Domain.Constants;
using InfraSphere.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace InfraSphere.IntegrationTests;

/// <summary>
/// Work orders and planned maintenance against a real PostgreSQL: the identity-assigned
/// number, the unique index that makes generation idempotent, and the state machine
/// end to end across two people.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class MaintenanceTests
{
    private readonly InfraSphereApiFactory _api;

    public MaintenanceTests(InfraSphereApiFactory api) => _api = api;

    [Fact]
    public async Task A_work_order_goes_from_draft_to_closed_across_a_technician_and_a_supervisor()
    {
        using var admin = await _api.AdminClientAsync();
        var site = await _api.GivenSiteAsync();
        using var technician = await TechnicianAtAsync(admin, site.Id);

        var create = await admin.PostJsonAsync("/api/v1/maintenance/work-orders", new CreateWorkOrderRequest { Title = "Leaking valve", SiteId = site.Id });
        create.StatusCode.Should().Be(HttpStatusCode.Created);
        var workOrder = await create.ReadAsync<WorkOrderDetailResponse>();
        workOrder.Reference.Should().MatchRegex(@"^WO-\d{6}$");

        var assignees = await (await admin.GetAsync($"/api/v1/maintenance/assignees?siteId={site.Id}")).ReadAsync<List<AssigneeResponse>>();
        var tech = assignees.Single(a => a.Email == technician.Email);

        await Expect(admin, workOrder.Id, "assign", new WorkOrderActionRequest { AssigneeUserId = tech.Id }, WorkOrderStatus.Assigned);
        await Expect(technician.Client, workOrder.Id, "start", new WorkOrderActionRequest(), WorkOrderStatus.InProgress);

        (await technician.Client.PostJsonAsync($"/api/v1/maintenance/work-orders/{workOrder.Id}/logs",
            new AddWorkOrderLogRequest { Type = WorkOrderLogType.Part, PartDescription = "Valve", Quantity = 1, UnitCost = 45m }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        await Expect(technician.Client, workOrder.Id, "complete", new WorkOrderActionRequest { Notes = "Replaced" }, WorkOrderStatus.Completed);

        // The technician cannot sign off: verify needs maintenance.approve.
        await (await technician.Client.PostJsonAsync($"/api/v1/maintenance/work-orders/{workOrder.Id}/verify", new WorkOrderActionRequest()))
            .ShouldBeProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.PermissionDenied);

        await Expect(admin, workOrder.Id, "verify", new WorkOrderActionRequest(), WorkOrderStatus.Verified);
        var closed = await Expect(admin, workOrder.Id, "close", new WorkOrderActionRequest(), WorkOrderStatus.Closed);

        closed.ActualCost.Should().Be(45m);
        closed.Logs.Where(l => l.Type == WorkOrderLogType.StatusChange).Select(l => l.ToStatus).Should().Equal(
            WorkOrderStatus.Closed, WorkOrderStatus.Verified, WorkOrderStatus.Completed,
            WorkOrderStatus.InProgress, WorkOrderStatus.Assigned, WorkOrderStatus.Draft);
    }

    [Fact]
    public async Task An_illegal_transition_is_a_conflict()
    {
        using var admin = await _api.AdminClientAsync();
        var site = await _api.GivenSiteAsync();
        var workOrder = await (await admin.PostJsonAsync("/api/v1/maintenance/work-orders", new CreateWorkOrderRequest { Title = "x", SiteId = site.Id }))
            .ReadAsync<WorkOrderDetailResponse>();

        var response = await admin.PostJsonAsync($"/api/v1/maintenance/work-orders/{workOrder.Id}/close", new WorkOrderActionRequest());

        await response.ShouldBeProblemAsync(HttpStatusCode.Conflict, ErrorCodes.WorkOrderInvalidTransition);
    }

    [Fact]
    public async Task Generating_planned_work_twice_raises_it_once()
    {
        using var admin = await _api.AdminClientAsync();
        var site = await _api.GivenSiteAsync();
        var category = await (await admin.PostJsonAsync("/api/v1/assets/categories", new CreateAssetCategoryRequest
        {
            Code = $"P{Guid.NewGuid():N}"[..12],
            Name = "Pumps"
        })).ReadAsync<AssetCategoryResponse>();
        var asset = await (await admin.PostJsonAsync("/api/v1/assets", new CreateAssetRequest
        {
            AssetTag = $"PMP-{Guid.NewGuid():N}"[..16],
            Name = "Pump",
            SiteId = site.Id,
            CategoryId = category.Id,
            InitialStatus = AssetStatus.InService
        })).ReadAsync<AssetDetailResponse>();

        var plan = await admin.PostJsonAsync("/api/v1/maintenance/plans", new CreateMaintenancePlanRequest
        {
            Name = "Monthly pump check",
            SiteId = site.Id,
            AssetId = asset.Id,
            IntervalUnit = RecurrenceUnit.Month,
            NextDueOn = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1)),
            Tasks = new[] { "Check seals", "Check vibration" }
        });
        plan.StatusCode.Should().Be(HttpStatusCode.Created);

        (await admin.PostAsync("/api/v1/maintenance/plans/generate", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await admin.PostAsync("/api/v1/maintenance/plans/generate", null)).StatusCode.Should().Be(HttpStatusCode.OK);

        var raised = await _api.WithDbAsync(db => db.WorkOrders.Include(w => w.Tasks).Where(w => w.AssetId == asset.Id).ToListAsync());
        raised.Should().ContainSingle();
        raised[0].Status.Should().Be(WorkOrderStatus.Approved);
        raised[0].Tasks.Should().HaveCount(2);
    }

    private static async Task<WorkOrderDetailResponse> Expect(HttpClient client, Guid id, string action, WorkOrderActionRequest body, WorkOrderStatus expected)
    {
        var response = await client.PostJsonAsync($"/api/v1/maintenance/work-orders/{id}/{action}", body);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var detail = await response.ReadAsync<WorkOrderDetailResponse>();
        detail.Status.Should().Be(expected);
        return detail;
    }

    private sealed record Technician(HttpClient Client, string Email) : IDisposable
    {
        public void Dispose() => Client.Dispose();
    }

    private async Task<Technician> TechnicianAtAsync(HttpClient admin, Guid siteId)
    {
        var user = await _api.CreateUserAsync(SystemRoles.Technician);
        await admin.PutJsonAsync($"/api/v1/users/{user.Id}", new UpdateUserRequest { FirstName = "Sam", LastName = "Okafor", PrimarySiteId = siteId });
        var session = await _api.LoginAsync(user.Email, user.Password);
        return new Technician(_api.Authenticated(session.AccessToken), user.Email);
    }
}
