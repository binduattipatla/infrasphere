using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Assets;
using InfraSphere.Application.DTOs.Compliance;
using InfraSphere.Application.DTOs.Space;
using InfraSphere.Domain.Constants;
using InfraSphere.Domain.Enums;

namespace InfraSphere.IntegrationTests;

/// <summary>
/// Compliance and space against a real PostgreSQL: the status filter translated to SQL,
/// a failure raising a work order, the audit trail, allocation capacity and utilisation.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class ComplianceAndSpaceTests
{
    private readonly InfraSphereApiFactory _api;

    public ComplianceAndSpaceTests(InfraSphereApiFactory api) => _api = api;

    [Fact]
    public async Task A_failed_check_makes_the_obligation_non_compliant_and_raises_remedial_work()
    {
        using var admin = await _api.AdminClientAsync();
        var site = await _api.GivenSiteAsync();

        var created = await admin.PostJsonAsync("/api/v1/compliance/obligations", new CreateObligationRequest
        {
            Code = $"OB-{Guid.NewGuid():N}"[..16],
            Title = "Lift thorough examination",
            Regime = "LOLER",
            SiteId = site.Id,
            IntervalUnit = RecurrenceUnit.Month,
            IntervalValue = 6,
            NextDueOn = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(10))
        });
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var obligation = await created.ReadAsync<ObligationDetailResponse>();
        obligation.Status.Should().Be(ComplianceStatus.DueSoon);

        var attested = await (await admin.PostJsonAsync($"/api/v1/compliance/obligations/{obligation.Id}/attestations", new RecordAttestationRequest
        {
            PerformedOn = DateOnly.FromDateTime(DateTime.UtcNow),
            Outcome = AttestationOutcome.Fail,
            EvidenceReference = "RPT-9",
            RaiseWorkOrder = true
        })).ReadAsync<ObligationDetailResponse>();

        attested.Status.Should().Be(ComplianceStatus.NonCompliant);
        attested.Attestations.Single().WorkOrderReference.Should().MatchRegex(@"^WO-\d{6}$");

        var nonCompliant = await (await admin.GetAsync($"/api/v1/compliance/obligations?siteId={site.Id}&status=NonCompliant"))
            .ReadAsync<PagedResult<ObligationSummaryResponse>>();
        nonCompliant.Items.Select(o => o.Id).Should().Equal(obligation.Id);

        var trail = await (await admin.GetAsync($"/api/v1/compliance/audit-trail?eventType={AuditEvents.ObligationAttested}"))
            .ReadAsync<PagedResult<AuditLogResponse>>();
        trail.Items.Should().Contain(e => e.EntityId == obligation.Id.ToString());
    }

    [Fact]
    public async Task A_desk_takes_one_allocation_and_utilisation_counts_it()
    {
        using var admin = await _api.AdminClientAsync();
        var site = await _api.GivenSiteAsync();
        var floor = await (await admin.PostJsonAsync($"/api/v1/sites/{site.Id}/locations", new CreateLocationRequest
        {
            Type = LocationType.Floor,
            Code = "F2",
            Name = "Second floor"
        })).ReadAsync<LocationResponse>();

        var desk = await (await admin.PostJsonAsync("/api/v1/space/workspaces", new CreateWorkspaceRequest
        {
            SiteId = site.Id,
            LocationId = floor.Id,
            Code = "D001",
            Name = "Desk 1",
            Type = WorkspaceType.Desk,
            Capacity = 1
        })).ReadAsync<WorkspaceResponse>();

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        (await admin.PostJsonAsync($"/api/v1/space/workspaces/{desk.Id}/allocations", new AllocateWorkspaceRequest { Team = "Finance", StartsOn = today }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        await (await admin.PostJsonAsync($"/api/v1/space/workspaces/{desk.Id}/allocations", new AllocateWorkspaceRequest { Team = "Legal", StartsOn = today }))
            .ShouldBeProblemAsync(HttpStatusCode.Conflict, ErrorCodes.WorkspaceFull);

        (await admin.PostJsonAsync("/api/v1/space/occupancy", new RecordOccupancyRequest
        {
            LocationId = floor.Id,
            ObservedAtUtc = DateTime.UtcNow.AddHours(-1),
            Occupants = 1
        })).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var utilisation = await (await admin.GetAsync($"/api/v1/space/utilisation?siteId={site.Id}")).ReadAsync<UtilisationResponse>();
        utilisation.Capacity.Should().Be(1);
        utilisation.AllocatedWorkspaces.Should().Be(1);
        utilisation.Locations.Single(l => l.LocationId == floor.Id).PeakUtilisationPercent.Should().Be(100m);
    }
}
