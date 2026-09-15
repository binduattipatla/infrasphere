using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Maintenance;
using InfraSphere.Application.DTOs.Vendors;
using InfraSphere.Domain.Constants;
using InfraSphere.Domain.Enums;

namespace InfraSphere.IntegrationTests;

/// <summary>
/// The vendor scope against a real PostgreSQL: a vendor user, linked through a contact,
/// sees their company's work and nothing else.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class VendorTests
{
    private readonly InfraSphereApiFactory _api;

    public VendorTests(InfraSphereApiFactory api) => _api = api;

    [Fact]
    public async Task A_vendor_user_sees_and_works_only_their_companys_jobs()
    {
        using var admin = await _api.AdminClientAsync();
        var site = await _api.GivenSiteAsync();
        var vendor = await ActiveVendorAsync(admin);

        var contract = await admin.PostJsonAsync($"/api/v1/vendors/{vendor.Id}/contracts", new CreateContractRequest
        {
            Reference = $"C-{Guid.NewGuid():N}"[..12],
            Title = "HVAC maintenance",
            StartsOn = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1)),
            EndsOn = DateOnly.FromDateTime(DateTime.UtcNow.AddYears(1)),
            ServiceLevels = new[] { new ServiceLevelRequest { Priority = WorkOrderPriority.Medium, ResponseMinutes = 120, ResolutionMinutes = 1440 } }
        });
        contract.StatusCode.Should().Be(HttpStatusCode.Created);

        var theirs = await RaiseAsync(admin, site.Id);
        var notTheirs = await RaiseAsync(admin, site.Id);

        var assigned = await (await admin.PostJsonAsync($"/api/v1/maintenance/work-orders/{theirs.Id}/assign", new WorkOrderActionRequest { VendorId = vendor.Id }))
            .ReadAsync<WorkOrderDetailResponse>();
        assigned.AssignedVendorName.Should().Be(vendor.Name);
        assigned.DueAtUtc.Should().NotBeNull("the contract's resolution target sets the due date");

        var vendorUser = await _api.CreateUserAsync(SystemRoles.VendorUser);
        (await admin.PostJsonAsync($"/api/v1/vendors/{vendor.Id}/contacts", new VendorContactRequest { Name = "Pat", UserId = vendorUser.Id }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        using var client = _api.Authenticated((await _api.LoginAsync(vendorUser.Email, vendorUser.Password)).AccessToken);

        var list = await (await client.GetAsync("/api/v1/maintenance/work-orders?pageSize=200")).ReadAsync<PagedResult<WorkOrderSummaryResponse>>();
        list.Items.Select(w => w.Id).Should().Equal(theirs.Id);

        await (await client.GetAsync($"/api/v1/maintenance/work-orders/{notTheirs.Id}"))
            .ShouldBeProblemAsync(HttpStatusCode.NotFound, ErrorCodes.WorkOrderNotFound);

        (await client.PostJsonAsync($"/api/v1/maintenance/work-orders/{theirs.Id}/start", new WorkOrderActionRequest()))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        var vendors = await (await client.GetAsync("/api/v1/vendors")).ReadAsync<PagedResult<VendorSummaryResponse>>();
        vendors.Items.Select(v => v.Id).Should().Equal(vendor.Id);
    }

    [Fact]
    public async Task A_vendor_without_insurance_cannot_be_assigned_work()
    {
        using var admin = await _api.AdminClientAsync();
        var site = await _api.GivenSiteAsync();
        var created = await (await admin.PostJsonAsync("/api/v1/vendors", new CreateVendorRequest { Code = $"V{Guid.NewGuid():N}"[..10], Name = "Uninsured" }))
            .ReadAsync<VendorDetailResponse>();
        await admin.PutJsonAsync($"/api/v1/vendors/{created.Id}", new UpdateVendorRequest { Name = created.Name, Status = VendorStatus.Active });
        var workOrder = await RaiseAsync(admin, site.Id);

        var response = await admin.PostJsonAsync($"/api/v1/maintenance/work-orders/{workOrder.Id}/assign", new WorkOrderActionRequest { VendorId = created.Id });

        await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.VendorNotAssignable);
    }

    private static async Task<VendorDetailResponse> ActiveVendorAsync(HttpClient admin)
    {
        var created = await (await admin.PostJsonAsync("/api/v1/vendors", new CreateVendorRequest
        {
            Code = $"V{Guid.NewGuid():N}"[..10],
            Name = "Arctic Cooling"
        })).ReadAsync<VendorDetailResponse>();

        var updated = await admin.PutJsonAsync($"/api/v1/vendors/{created.Id}", new UpdateVendorRequest
        {
            Name = created.Name,
            Status = VendorStatus.Active,
            InsuranceExpiresOn = DateOnly.FromDateTime(DateTime.UtcNow.AddYears(1))
        });

        updated.StatusCode.Should().Be(HttpStatusCode.OK);
        return await updated.ReadAsync<VendorDetailResponse>();
    }

    private static async Task<WorkOrderDetailResponse> RaiseAsync(HttpClient admin, Guid siteId) =>
        await (await admin.PostJsonAsync("/api/v1/maintenance/work-orders", new CreateWorkOrderRequest { Title = "Chiller fault", SiteId = siteId }))
            .ReadAsync<WorkOrderDetailResponse>();
}
