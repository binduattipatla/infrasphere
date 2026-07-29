using FluentAssertions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Assets;
using InfraSphere.Application.DTOs.Sites;
using InfraSphere.Domain.Common;
using InfraSphere.Domain.Constants;
using InfraSphere.Domain.Entities;
using InfraSphere.Domain.Enums;

namespace InfraSphere.UnitTests;

/// <summary>Sites, site scope, and the two trees: categories and locations.</summary>
public sealed class SiteAndReferenceDataTests
{
    // -----------------------------------------------------------------
    // Scope
    // -----------------------------------------------------------------

    [Fact]
    public async Task Scope_is_the_primary_site_plus_every_assigned_site()
    {
        var harness = new AssetTestHarness();
        var phoenix = harness.GivenSite("PHX");
        var dallas = harness.GivenSite("DAL");
        var austin = harness.GivenSite("AUS");
        harness.ActingAt(phoenix, dallas);

        var scope = await harness.Scope().GetCurrentAsync();

        scope.IsGlobal.Should().BeFalse();
        scope.Includes(phoenix.Id).Should().BeTrue();
        scope.Includes(dallas.Id).Should().BeTrue();
        scope.Includes(austin.Id).Should().BeFalse();
    }

    [Fact]
    public async Task Global_scope_comes_from_the_permission_not_from_assignments()
    {
        var harness = new AssetTestHarness();
        var site = harness.GivenSite("PHX");
        harness.ActingGlobally();

        var scope = await harness.Scope().GetCurrentAsync();

        scope.IsGlobal.Should().BeTrue();
        scope.Includes(site.Id).Should().BeTrue();
    }

    [Fact]
    public async Task An_anonymous_caller_has_no_scope()
    {
        var harness = new AssetTestHarness();
        var site = harness.GivenSite("PHX");

        var scope = await harness.Scope().GetCurrentAsync();

        scope.Includes(site.Id).Should().BeFalse();
    }

    // -----------------------------------------------------------------
    // Sites
    // -----------------------------------------------------------------

    [Fact]
    public async Task A_site_code_is_stored_upper_case_and_must_be_unique()
    {
        var harness = new AssetTestHarness();
        harness.GivenSite("PHX-01");
        harness.ActingGlobally();

        var duplicate = await harness.Sites.CreateAsync(new CreateSiteRequest { Code = "phx-01", Name = "Phoenix", TimezoneId = "America/Phoenix" });
        var created = await harness.Sites.CreateAsync(new CreateSiteRequest { Code = "dal-01", Name = "Dallas", TimezoneId = "America/Chicago" });

        duplicate.Code.Should().Be(ErrorCodes.SiteCodeAlreadyInUse);
        created.Value!.Code.Should().Be("DAL-01");
        harness.Audited(AuditEvents.SiteCreated).Should().BeTrue();
    }

    [Fact]
    public async Task A_site_needs_a_time_zone_the_runtime_recognises()
    {
        var harness = new AssetTestHarness();
        harness.ActingGlobally();

        var result = await harness.Sites.CreateAsync(new CreateSiteRequest { Code = "PHX", Name = "Phoenix", TimezoneId = "Phoenix time" });

        result.Code.Should().Be(ErrorCodes.InvalidTimezone);
        result.Errors.Should().ContainKey("timezoneId");
    }

    [Fact]
    public async Task The_accessible_list_is_the_active_sites_in_scope()
    {
        var harness = new AssetTestHarness();
        var phoenix = harness.GivenSite("PHX");
        var dallas = harness.GivenSite("DAL", isActive: false);
        harness.GivenSite("AUS");
        harness.ActingAt(phoenix, dallas);

        var result = await harness.Sites.ListAccessibleAsync();

        result.Value!.Select(s => s.Code).Should().Equal("PHX");
    }

    // -----------------------------------------------------------------
    // Categories
    // -----------------------------------------------------------------

    [Fact]
    public async Task A_child_category_extends_its_parents_path()
    {
        var harness = new AssetTestHarness();
        var hvac = harness.GivenCategory("HVAC");

        var result = await harness.Categories.CreateAsync(new CreateAssetCategoryRequest
        {
            ParentCategoryId = hvac.Id,
            Code = "chiller",
            Name = "Chillers"
        });

        result.Value!.Path.Should().Be("HVAC/CHILLER");
        result.Value.Depth.Should().Be(1);
    }

    [Fact]
    public async Task Category_codes_are_unique_across_the_whole_tree()
    {
        var harness = new AssetTestHarness();
        var hvac = harness.GivenCategory("HVAC");
        harness.GivenCategory("PUMP", hvac);

        var result = await harness.Categories.CreateAsync(new CreateAssetCategoryRequest { Code = "PUMP", Name = "Pumps" });

        result.Code.Should().Be(ErrorCodes.CategoryCodeAlreadyInUse);
    }

    [Fact]
    public async Task Nothing_can_be_added_under_an_inactive_category()
    {
        var harness = new AssetTestHarness();
        var legacy = harness.GivenCategory("LEGACY", isActive: false);

        var result = await harness.Categories.CreateAsync(new CreateAssetCategoryRequest { ParentCategoryId = legacy.Id, Code = "CRT", Name = "CRT" });

        result.Code.Should().Be(ErrorCodes.CategoryInactive);
    }

    [Fact]
    public async Task The_category_list_leaves_out_inactive_ones_unless_asked()
    {
        var harness = new AssetTestHarness();
        harness.GivenCategory("HVAC");
        harness.GivenCategory("LEGACY", isActive: false);

        var active = await harness.Categories.ListAsync(includeInactive: false);
        var all = await harness.Categories.ListAsync(includeInactive: true);

        active.Value!.Select(c => c.Code).Should().Equal("HVAC");
        all.Value!.Should().HaveCount(2);
    }

    // -----------------------------------------------------------------
    // Locations
    // -----------------------------------------------------------------

    [Fact]
    public async Task A_location_can_only_sit_under_a_location_in_the_same_site()
    {
        var harness = new AssetTestHarness();
        var phoenix = harness.GivenSite("PHX");
        var dallas = harness.GivenSite("DAL");
        var dallasBuilding = harness.GivenLocation(dallas, "B1");
        harness.ActingGlobally();

        var result = await harness.Locations.CreateAsync(phoenix.Id, new CreateLocationRequest
        {
            ParentLocationId = dallasBuilding.Id,
            Type = LocationType.Floor,
            Code = "F2",
            Name = "Second floor"
        });

        result.Code.Should().Be(ErrorCodes.LocationNotFound);
    }

    [Fact]
    public async Task A_floor_extends_its_buildings_path()
    {
        var harness = new AssetTestHarness();
        var site = harness.GivenSite("PHX");
        var building = harness.GivenLocation(site, "B1");
        harness.ActingAt(site);

        var result = await harness.Locations.CreateAsync(site.Id, new CreateLocationRequest
        {
            ParentLocationId = building.Id,
            Type = LocationType.Floor,
            Code = "f2",
            Name = "Second floor"
        });

        result.Value!.Path.Should().Be("B1/F2");
        result.Value.Depth.Should().Be(1);
    }

    [Fact]
    public async Task Location_codes_are_unique_within_a_site_but_may_repeat_across_sites()
    {
        var harness = new AssetTestHarness();
        var phoenix = harness.GivenSite("PHX");
        var dallas = harness.GivenSite("DAL");
        harness.GivenLocation(phoenix, "B1");
        harness.ActingGlobally();

        var samesite = await harness.Locations.CreateAsync(phoenix.Id, new CreateLocationRequest { Type = LocationType.Building, Code = "B1", Name = "Again" });
        var othersite = await harness.Locations.CreateAsync(dallas.Id, new CreateLocationRequest { Type = LocationType.Building, Code = "B1", Name = "Dallas B1" });

        samesite.Code.Should().Be(ErrorCodes.LocationCodeAlreadyInUse);
        othersite.Succeeded.Should().BeTrue();
    }

    [Fact]
    public async Task Another_sites_locations_are_invisible()
    {
        var harness = new AssetTestHarness();
        var phoenix = harness.GivenSite("PHX");
        var dallas = harness.GivenSite("DAL");
        harness.GivenLocation(dallas, "B1");
        harness.ActingAt(phoenix);

        var result = await harness.Locations.ListAsync(dallas.Id, includeInactive: false);

        result.Code.Should().Be(ErrorCodes.SiteNotFound);
    }
}

/// <summary>The status rules on the entity itself, which every caller goes through.</summary>
public sealed class AssetStatusRuleTests
{
    private static readonly DateOnly Today = new(2026, 3, 1);

    [Theory]
    [InlineData(AssetStatus.Planned, AssetStatus.InService, true)]
    [InlineData(AssetStatus.Planned, AssetStatus.OutOfService, true)]
    [InlineData(AssetStatus.InService, AssetStatus.UnderMaintenance, true)]
    [InlineData(AssetStatus.UnderMaintenance, AssetStatus.InService, true)]
    [InlineData(AssetStatus.InService, AssetStatus.InService, false)]
    [InlineData(AssetStatus.InService, AssetStatus.Planned, false)]
    [InlineData(AssetStatus.InService, AssetStatus.Retired, false)]
    [InlineData(AssetStatus.Retired, AssetStatus.InService, false)]
    [InlineData(AssetStatus.Disposed, AssetStatus.InService, false)]
    public void Status_transitions(AssetStatus from, AssetStatus to, bool allowed)
    {
        var asset = new Asset { Status = from };

        asset.CanChangeStatusTo(to).Should().Be(allowed);
    }

    [Fact]
    public void A_refused_transition_throws_with_a_stable_code()
    {
        var asset = new Asset { Status = AssetStatus.Retired, RetiredAtUtc = DateTime.UtcNow };

        var act = () => asset.ChangeStatus(AssetStatus.InService, Today);

        act.Should().Throw<DomainException>().Which.Code.Should().Be(Asset.InvalidStatusTransitionCode);
    }

    [Fact]
    public void Commissioning_keeps_a_date_that_was_already_recorded()
    {
        var asset = new Asset { Status = AssetStatus.Planned, CommissionedOn = new DateOnly(2025, 6, 30) };

        var commissioned = asset.ChangeStatus(AssetStatus.InService, Today);

        commissioned.Should().BeTrue();
        asset.CommissionedOn.Should().Be(new DateOnly(2025, 6, 30));
    }

    [Fact]
    public void Only_the_first_move_out_of_planned_commissions()
    {
        var asset = new Asset { Status = AssetStatus.InService };

        asset.ChangeStatus(AssetStatus.OutOfService, Today).Should().BeFalse();
        asset.CommissionedOn.Should().BeNull();
    }
}
