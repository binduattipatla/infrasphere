using System.Net.Http.Json;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Assets;
using InfraSphere.Application.DTOs.Roles;
using InfraSphere.Application.DTOs.Sites;
using InfraSphere.Application.DTOs.Users;
using InfraSphere.Domain.Constants;
using InfraSphere.Domain.Entities;
using InfraSphere.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace InfraSphere.IntegrationTests;

/// <summary>
/// The asset register against a real PostgreSQL: the things the unit suite cannot prove,
/// because they live in SQL — the scope predicate, the xmin concurrency token, the
/// composite site keys, and the path prefix match.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class AssetRegisterTests
{
    private readonly InfraSphereApiFactory _api;

    public AssetRegisterTests(InfraSphereApiFactory api) => _api = api;

    [Fact]
    public async Task An_asset_can_be_registered_commissioned_moved_and_retired_with_a_full_history()
    {
        using var admin = await _api.AdminClientAsync();
        var site = await _api.GivenSiteAsync();
        var category = await GivenCategoryAsync(admin);
        var building = await GivenLocationAsync(admin, site.Id);

        var create = await admin.PostJsonAsync("/api/v1/assets", new CreateAssetRequest
        {
            AssetTag = UniqueTag(),
            Name = "Chiller 1",
            SiteId = site.Id,
            CategoryId = category.Id,
            PurchaseCost = 125_000m,
            CurrencyCode = "usd"
        });

        create.StatusCode.Should().Be(HttpStatusCode.Created);
        create.Headers.Location.Should().NotBeNull();
        var asset = await create.ReadAsync<AssetDetailResponse>();
        asset.Status.Should().Be(AssetStatus.Planned);
        asset.CurrencyCode.Should().Be("USD");

        (await admin.PostJsonAsync($"/api/v1/assets/{asset.Id}/status", new ChangeAssetStatusRequest { Status = AssetStatus.InService }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        (await admin.PostJsonAsync($"/api/v1/assets/{asset.Id}/move", new MoveAssetRequest { SiteId = site.Id, LocationId = building.Id }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        var retire = await admin.PostJsonAsync($"/api/v1/assets/{asset.Id}/retire", new RetireAssetRequest { Reason = "Replaced" });
        retire.StatusCode.Should().Be(HttpStatusCode.OK);
        (await retire.ReadAsync<AssetDetailResponse>()).Status.Should().Be(AssetStatus.Retired);

        var history = await (await admin.GetAsync($"/api/v1/assets/{asset.Id}/history")).ReadAsync<List<AssetLifecycleEventResponse>>();

        history.Select(e => e.EventType).Should().Equal(
            AssetLifecycleEventType.Retired,
            AssetLifecycleEventType.Relocated,
            AssetLifecycleEventType.Commissioned,
            AssetLifecycleEventType.Registered);

        history[1].ToLocationPath.Should().Be(building.Path);
    }

    [Fact]
    public async Task A_second_save_from_the_same_copy_is_refused()
    {
        using var admin = await _api.AdminClientAsync();
        var site = await _api.GivenSiteAsync();
        var category = await GivenCategoryAsync(admin);
        var asset = await GivenAssetAsync(admin, site.Id, category.Id);

        var first = await admin.PutJsonAsync($"/api/v1/assets/{asset.Id}", EditOf(asset) with { Name = "First" });
        var second = await admin.PutJsonAsync($"/api/v1/assets/{asset.Id}", EditOf(asset) with { Name = "Second" });

        first.StatusCode.Should().Be(HttpStatusCode.OK);
        (await first.ReadAsync<AssetDetailResponse>()).Version.Should().NotBe(asset.Version, "xmin moves on every write");
        await second.ShouldBeProblemAsync(HttpStatusCode.Conflict, ErrorCodes.ConcurrentUpdate);
    }

    [Fact]
    public async Task A_user_scoped_to_one_site_cannot_see_another_sites_assets()
    {
        using var admin = await _api.AdminClientAsync();
        var home = await _api.GivenSiteAsync();
        var elsewhere = await _api.GivenSiteAsync();
        var category = await GivenCategoryAsync(admin);
        var visible = await GivenAssetAsync(admin, home.Id, category.Id);
        var hidden = await GivenAssetAsync(admin, elsewhere.Id, category.Id);

        using var scoped = await ScopedClientAsync(admin, home.Id);

        var list = await (await scoped.GetAsync($"/api/v1/assets?pageSize=200&search={visible.AssetTag[..6]}")).ReadAsync<PagedResult<AssetSummaryResponse>>();
        list.Items.Should().OnlyContain(a => a.SiteId == home.Id);

        await (await scoped.GetAsync($"/api/v1/assets/{hidden.Id}")).ShouldBeProblemAsync(HttpStatusCode.NotFound, ErrorCodes.AssetNotFound);
        (await scoped.GetAsync($"/api/v1/assets/{visible.Id}")).StatusCode.Should().Be(HttpStatusCode.OK);

        var create = await scoped.PostJsonAsync("/api/v1/assets", new CreateAssetRequest
        {
            AssetTag = UniqueTag(),
            Name = "Not yours",
            SiteId = elsewhere.Id,
            CategoryId = category.Id
        });
        await create.ShouldBeProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.SiteOutOfScope);

        var sites = await (await scoped.GetAsync("/api/v1/sites/accessible")).ReadAsync<List<SiteResponse>>();
        sites.Select(s => s.Id).Should().Equal(home.Id);
    }

    [Fact]
    public async Task A_transfer_moves_site_and_location_in_one_statement()
    {
        // The composite foreign key refuses any row whose location is in a different site.
        // If the two columns were written separately, this would fail with a 409 from the
        // database rather than succeed.
        using var admin = await _api.AdminClientAsync();
        var from = await _api.GivenSiteAsync();
        var to = await _api.GivenSiteAsync();
        var category = await GivenCategoryAsync(admin);
        var fromRoom = await GivenLocationAsync(admin, from.Id);
        var toRoom = await GivenLocationAsync(admin, to.Id);
        var asset = await GivenAssetAsync(admin, from.Id, category.Id, fromRoom.Id);

        var move = await admin.PostJsonAsync($"/api/v1/assets/{asset.Id}/move", new MoveAssetRequest { SiteId = to.Id, LocationId = toRoom.Id });

        move.StatusCode.Should().Be(HttpStatusCode.OK);
        var moved = await move.ReadAsync<AssetDetailResponse>();
        moved.SiteId.Should().Be(to.Id);
        moved.LocationId.Should().Be(toRoom.Id);

        var audited = await _api.WithDbAsync(db => db.AuditLogs.AnyAsync(a =>
            a.EventType == AuditEvents.AssetTransferred && a.EntityId == asset.Id.ToString()));
        audited.Should().BeTrue();
    }

    [Fact]
    public async Task Filtering_by_a_category_includes_its_descendants()
    {
        using var admin = await _api.AdminClientAsync();
        var site = await _api.GivenSiteAsync();
        var parent = await GivenCategoryAsync(admin);
        var child = await GivenCategoryAsync(admin, parent.Id);
        var unrelated = await GivenCategoryAsync(admin);

        var inParent = await GivenAssetAsync(admin, site.Id, parent.Id);
        var inChild = await GivenAssetAsync(admin, site.Id, child.Id);
        await GivenAssetAsync(admin, site.Id, unrelated.Id);

        var page = await (await admin.GetAsync($"/api/v1/assets?siteId={site.Id}&categoryId={parent.Id}")).ReadAsync<PagedResult<AssetSummaryResponse>>();

        page.Items.Select(a => a.Id).Should().BeEquivalentTo(new[] { inParent.Id, inChild.Id });
        child.Path.Should().StartWith(parent.Path + "/");
    }

    [Fact]
    public async Task An_unknown_sort_key_is_refused()
    {
        using var admin = await _api.AdminClientAsync();

        var response = await admin.GetAsync("/api/v1/assets?sortBy=colour");

        await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest);
    }

    [Fact]
    public async Task A_technician_can_read_and_edit_but_not_register_or_retire()
    {
        using var admin = await _api.AdminClientAsync();
        var site = await _api.GivenSiteAsync();
        var category = await GivenCategoryAsync(admin);
        var asset = await GivenAssetAsync(admin, site.Id, category.Id);

        var technician = await _api.CreateUserAsync(SystemRoles.Technician);
        await admin.PutJsonAsync($"/api/v1/users/{technician.Id}", new UpdateUserRequest
        {
            FirstName = "Sam",
            LastName = "Okafor",
            PrimarySiteId = site.Id
        });
        using var client = _api.Authenticated((await _api.LoginAsync(technician.Email, technician.Password)).AccessToken);

        (await client.GetAsync($"/api/v1/assets/{asset.Id}")).StatusCode.Should().Be(HttpStatusCode.OK);

        var register = await client.PostJsonAsync("/api/v1/assets", new CreateAssetRequest { AssetTag = UniqueTag(), Name = "x", SiteId = site.Id, CategoryId = category.Id });
        await register.ShouldBeProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.PermissionDenied);

        var retire = await client.PostJsonAsync($"/api/v1/assets/{asset.Id}/retire", new RetireAssetRequest());
        await retire.ShouldBeProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.PermissionDenied);
    }

    [Fact]
    public async Task Sites_can_be_created_and_their_codes_are_unique()
    {
        using var admin = await _api.AdminClientAsync();
        var code = $"IT-{Guid.NewGuid():N}"[..16];

        var create = await admin.PostJsonAsync("/api/v1/sites", new CreateSiteRequest { Code = code, Name = "Integration campus", TimezoneId = "UTC" });
        var again = await admin.PostJsonAsync("/api/v1/sites", new CreateSiteRequest { Code = code.ToLowerInvariant(), Name = "Again", TimezoneId = "UTC" });

        create.StatusCode.Should().Be(HttpStatusCode.Created);
        (await create.ReadAsync<SiteResponse>()).Code.Should().Be(code.ToUpperInvariant());
        await again.ShouldBeProblemAsync(HttpStatusCode.Conflict, ErrorCodes.SiteCodeAlreadyInUse);
    }

    // -----------------------------------------------------------------
    // Helpers
    // -----------------------------------------------------------------

    private static string UniqueTag() => $"IT-{Guid.NewGuid():N}"[..20].ToUpperInvariant();

    private static UpdateAssetRequest EditOf(AssetDetailResponse asset) => new()
    {
        AssetTag = asset.AssetTag,
        Name = asset.Name,
        CategoryId = asset.CategoryId,
        Criticality = asset.Criticality,
        Version = asset.Version
    };

    private static async Task<AssetCategoryResponse> GivenCategoryAsync(HttpClient admin, Guid? parentId = null)
    {
        var response = await admin.PostJsonAsync("/api/v1/assets/categories", new CreateAssetCategoryRequest
        {
            ParentCategoryId = parentId,
            Code = $"C{Guid.NewGuid():N}"[..12],
            Name = "Integration category"
        });

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return await response.ReadAsync<AssetCategoryResponse>();
    }

    private static async Task<LocationResponse> GivenLocationAsync(HttpClient admin, Guid siteId)
    {
        var response = await admin.PostJsonAsync($"/api/v1/sites/{siteId}/locations", new CreateLocationRequest
        {
            Type = LocationType.Building,
            Code = $"B{Guid.NewGuid():N}"[..10],
            Name = "Building"
        });

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return await response.ReadAsync<LocationResponse>();
    }

    private static async Task<AssetDetailResponse> GivenAssetAsync(HttpClient admin, Guid siteId, Guid categoryId, Guid? locationId = null)
    {
        var response = await admin.PostJsonAsync("/api/v1/assets", new CreateAssetRequest
        {
            AssetTag = UniqueTag(),
            Name = "Integration asset",
            SiteId = siteId,
            CategoryId = categoryId,
            LocationId = locationId,
            InitialStatus = AssetStatus.InService
        });

        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<AssetDetailResponse>();
    }

    /// <summary>A user holding every asset permission but no global scope, assigned to one site.</summary>
    private async Task<HttpClient> ScopedClientAsync(HttpClient admin, Guid siteId)
    {
        var roleName = $"Site asset manager {Guid.NewGuid():N}"[..40];
        var role = await admin.PostAsJsonAsync("/api/v1/roles", new CreateRoleRequest
        {
            Name = roleName,
            Permissions = new[]
            {
                Permissions.Assets.Read,
                Permissions.Assets.Create,
                Permissions.Assets.Update,
                Permissions.Assets.Retire,
                Permissions.Assets.Transfer
            }
        });
        role.StatusCode.Should().Be(HttpStatusCode.Created);

        var email = InfraSphereApiFactory.UniqueEmail();
        var user = await admin.PostJsonAsync("/api/v1/users", new CreateUserRequest
        {
            Email = email,
            Password = InfraSphereApiFactory.DefaultPassword,
            FirstName = "Site",
            LastName = "Scoped",
            PrimarySiteId = siteId,
            Roles = new[] { roleName }
        });
        user.StatusCode.Should().Be(HttpStatusCode.Created);

        var session = await _api.LoginAsync(email, InfraSphereApiFactory.DefaultPassword);
        return _api.Authenticated(session.AccessToken);
    }
}
