using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Helpdesk;
using InfraSphere.Application.DTOs.Maintenance;
using InfraSphere.Application.DTOs.Users;
using InfraSphere.Domain.Constants;
using InfraSphere.Domain.Enums;

namespace InfraSphere.IntegrationTests;

/// <summary>
/// The helpdesk against a real PostgreSQL: the requester scope, the seeded categories and
/// SLA policies, and escalation into a work order whose completion resolves the ticket.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class HelpdeskTests
{
    private readonly InfraSphereApiFactory _api;

    public HelpdeskTests(InfraSphereApiFactory api) => _api = api;

    [Fact]
    public async Task A_self_registered_user_raises_a_ticket_that_only_they_and_the_helpdesk_can_see()
    {
        using var admin = await _api.AdminClientAsync();
        var site = await _api.GivenSiteAsync();

        var requester = await _api.RegisterAsync();
        using var client = _api.Authenticated(requester.Session.AccessToken);

        var categories = await (await client.GetAsync("/api/v1/helpdesk/categories")).ReadAsync<List<RequestCategoryResponse>>();
        categories.Should().NotBeEmpty("the seeder provides starter categories");

        var created = await client.PostJsonAsync("/api/v1/helpdesk/requests", new CreateServiceRequestRequest
        {
            Title = "No hot water in the kitchen",
            SiteId = site.Id,
            CategoryId = categories[0].Id
        });
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var ticket = await created.ReadAsync<ServiceRequestDetailResponse>();
        ticket.Reference.Should().MatchRegex(@"^SR-\d{6}$");
        ticket.ResolutionTargetMinutes.Should().NotBeNull("the seeded estate-wide SLA applies");

        var other = await _api.RegisterAsync();
        using var otherClient = _api.Authenticated(other.Session.AccessToken);
        await (await otherClient.GetAsync($"/api/v1/helpdesk/requests/{ticket.Id}"))
            .ShouldBeProblemAsync(HttpStatusCode.NotFound, ErrorCodes.ServiceRequestNotFound);

        var mine = await (await client.GetAsync("/api/v1/helpdesk/requests")).ReadAsync<PagedResult<ServiceRequestSummaryResponse>>();
        mine.Items.Select(i => i.Id).Should().Equal(ticket.Id);

        (await admin.GetAsync($"/api/v1/helpdesk/requests/{ticket.Id}")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Completing_the_escalated_work_order_resolves_the_ticket()
    {
        using var admin = await _api.AdminClientAsync();
        var site = await _api.GivenSiteAsync();
        var category = (await (await admin.GetAsync("/api/v1/helpdesk/categories")).ReadAsync<List<RequestCategoryResponse>>())[0];

        var ticket = await (await admin.PostJsonAsync("/api/v1/helpdesk/requests", new CreateServiceRequestRequest
        {
            Title = "AHU making a grinding noise",
            SiteId = site.Id,
            CategoryId = category.Id
        })).ReadAsync<ServiceRequestDetailResponse>();

        var escalated = await (await admin.PostJsonAsync($"/api/v1/helpdesk/requests/{ticket.Id}/escalate", new EscalateServiceRequestRequest()))
            .ReadAsync<ServiceRequestDetailResponse>();
        escalated.WorkOrderId.Should().NotBeNull();

        var technician = await _api.CreateUserAsync(SystemRoles.Technician);
        await admin.PutJsonAsync($"/api/v1/users/{technician.Id}", new UpdateUserRequest { FirstName = "Sam", LastName = "Okafor", PrimarySiteId = site.Id });
        using var tech = _api.Authenticated((await _api.LoginAsync(technician.Email, technician.Password)).AccessToken);

        var workOrderId = escalated.WorkOrderId!.Value;
        (await admin.PostJsonAsync($"/api/v1/maintenance/work-orders/{workOrderId}/assign", new WorkOrderActionRequest { AssigneeUserId = technician.Id }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await tech.PostJsonAsync($"/api/v1/maintenance/work-orders/{workOrderId}/start", new WorkOrderActionRequest())).StatusCode.Should().Be(HttpStatusCode.OK);
        (await tech.PostJsonAsync($"/api/v1/maintenance/work-orders/{workOrderId}/complete", new WorkOrderActionRequest { Notes = "Bearing replaced" }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        var resolved = await (await admin.GetAsync($"/api/v1/helpdesk/requests/{ticket.Id}")).ReadAsync<ServiceRequestDetailResponse>();
        resolved.Status.Should().Be(ServiceRequestStatus.Resolved);
        resolved.ResolutionNotes.Should().Contain("Bearing replaced");
    }

    [Fact]
    public async Task Waiting_on_the_requester_pauses_the_clock()
    {
        using var admin = await _api.AdminClientAsync();
        var site = await _api.GivenSiteAsync();
        var category = (await (await admin.GetAsync("/api/v1/helpdesk/categories")).ReadAsync<List<RequestCategoryResponse>>())[0];
        var ticket = await (await admin.PostJsonAsync("/api/v1/helpdesk/requests", new CreateServiceRequestRequest
        {
            Title = "Flickering light",
            SiteId = site.Id,
            CategoryId = category.Id
        })).ReadAsync<ServiceRequestDetailResponse>();

        await admin.PostJsonAsync($"/api/v1/helpdesk/requests/{ticket.Id}/start", new ServiceRequestActionRequest());
        var paused = await (await admin.PostJsonAsync($"/api/v1/helpdesk/requests/{ticket.Id}/await-requester", new ServiceRequestActionRequest { Notes = "Which floor?" }))
            .ReadAsync<ServiceRequestDetailResponse>();

        paused.Status.Should().Be(ServiceRequestStatus.AwaitingRequester);
        paused.IsPaused.Should().BeTrue();

        var resumed = await (await admin.PostJsonAsync($"/api/v1/helpdesk/requests/{ticket.Id}/resume", new ServiceRequestActionRequest()))
            .ReadAsync<ServiceRequestDetailResponse>();
        resumed.IsPaused.Should().BeFalse();
    }
}
