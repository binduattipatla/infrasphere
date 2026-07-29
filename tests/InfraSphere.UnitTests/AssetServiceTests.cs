using FluentAssertions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Assets;
using InfraSphere.Domain.Constants;
using InfraSphere.Domain.Entities;
using InfraSphere.Domain.Enums;

namespace InfraSphere.UnitTests;

/// <summary>
/// The asset register's rules: scope, history, placement, assemblies, status and retirement.
/// </summary>
public sealed class AssetServiceTests
{
    private static CreateAssetRequest NewAsset(Site site, AssetCategory category, string tag = "phx-ch-0001") => new()
    {
        AssetTag = tag,
        Name = "Chiller 1",
        SiteId = site.Id,
        CategoryId = category.Id
    };

    private static UpdateAssetRequest EditOf(Asset asset, Action<UpdateAssetRequestBuilder>? change = null)
    {
        var builder = new UpdateAssetRequestBuilder(asset);
        change?.Invoke(builder);
        return builder.Build();
    }

    // -----------------------------------------------------------------
    // Registration
    // -----------------------------------------------------------------

    [Fact]
    public async Task Registering_an_asset_normalises_the_tag_and_records_its_first_event()
    {
        var harness = new AssetTestHarness();
        var site = harness.GivenSite("PHX");
        var chillers = harness.GivenCategory("CHILLER", defaultCriticality: AssetCriticality.High);
        harness.ActingAt(site);

        var result = await harness.Assets.CreateAsync(NewAsset(site, chillers));

        result.Succeeded.Should().BeTrue(result.Message);
        result.Value!.AssetTag.Should().Be("PHX-CH-0001");
        result.Value.Status.Should().Be(AssetStatus.Planned);
        result.Value.Criticality.Should().Be(AssetCriticality.High, "the category's default applies when none is given");

        var asset = harness.AssetStore.Assets.Single();
        harness.EventsFor(asset).Should().ContainSingle()
            .Which.EventType.Should().Be(AssetLifecycleEventType.Registered);
        harness.Audited(AuditEvents.AssetRegistered).Should().BeTrue();
    }

    [Fact]
    public async Task Registering_equipment_already_running_commissions_it_today()
    {
        var harness = new AssetTestHarness();
        var site = harness.GivenSite("PHX");
        var category = harness.GivenCategory("CHILLER");
        harness.ActingAt(site);

        var result = await harness.Assets.CreateAsync(NewAsset(site, category) with { InitialStatus = AssetStatus.InService });

        result.Value!.Status.Should().Be(AssetStatus.InService);
        result.Value.CommissionedOn.Should().Be(DateOnly.FromDateTime(harness.Clock.UtcNow));
    }

    [Fact]
    public async Task A_new_asset_cannot_start_retired()
    {
        var harness = new AssetTestHarness();
        var site = harness.GivenSite("PHX");
        var category = harness.GivenCategory("CHILLER");
        harness.ActingAt(site);

        var result = await harness.Assets.CreateAsync(NewAsset(site, category) with { InitialStatus = AssetStatus.Retired });

        result.Code.Should().Be(ErrorCodes.InvalidStatusTransition);
        result.Errors.Should().ContainKey("initialStatus");
    }

    [Fact]
    public async Task Asset_tags_are_unique_across_the_estate_whatever_the_case()
    {
        var harness = new AssetTestHarness();
        var phoenix = harness.GivenSite("PHX");
        var dallas = harness.GivenSite("DAL");
        var category = harness.GivenCategory("CHILLER");
        harness.GivenAsset(dallas, category, "PHX-CH-0001");
        harness.ActingGlobally();

        var result = await harness.Assets.CreateAsync(NewAsset(phoenix, category, "phx-ch-0001"));

        result.Status.Should().Be(ResultStatus.Conflict);
        result.Code.Should().Be(ErrorCodes.AssetTagAlreadyInUse);
    }

    [Fact]
    public async Task An_asset_cannot_be_placed_in_another_sites_location()
    {
        // The database refuses this too, through the composite foreign key. The service
        // says so first, with a code a form can show against the field.
        var harness = new AssetTestHarness();
        var phoenix = harness.GivenSite("PHX");
        var dallas = harness.GivenSite("DAL");
        var category = harness.GivenCategory("CHILLER");
        var dallasPlantRoom = harness.GivenLocation(dallas, "PLANT");
        harness.ActingGlobally();

        var result = await harness.Assets.CreateAsync(NewAsset(phoenix, category) with { LocationId = dallasPlantRoom.Id });

        result.Code.Should().Be(ErrorCodes.LocationInOtherSite);
        result.Errors.Should().ContainKey("locationId");
    }

    [Fact]
    public async Task Registering_at_a_site_outside_your_scope_is_forbidden()
    {
        var harness = new AssetTestHarness();
        var phoenix = harness.GivenSite("PHX");
        var dallas = harness.GivenSite("DAL");
        var category = harness.GivenCategory("CHILLER");
        harness.ActingAt(phoenix);

        var result = await harness.Assets.CreateAsync(NewAsset(dallas, category));

        result.Status.Should().Be(ResultStatus.Forbidden);
        result.Code.Should().Be(ErrorCodes.SiteOutOfScope);
        harness.AssetStore.Assets.Should().BeEmpty();
    }

    [Fact]
    public async Task An_inactive_category_is_not_offered_for_new_assets()
    {
        var harness = new AssetTestHarness();
        var site = harness.GivenSite("PHX");
        var retiredCategory = harness.GivenCategory("CRT-MONITOR", isActive: false);
        harness.ActingAt(site);

        var result = await harness.Assets.CreateAsync(NewAsset(site, retiredCategory));

        result.Code.Should().Be(ErrorCodes.CategoryInactive);
    }

    [Fact]
    public async Task A_purchase_cost_needs_a_currency()
    {
        var harness = new AssetTestHarness();
        var site = harness.GivenSite("PHX");
        var category = harness.GivenCategory("CHILLER");
        harness.ActingAt(site);

        var result = await harness.Assets.CreateAsync(NewAsset(site, category) with { PurchaseCost = 125_000m });

        result.Code.Should().Be(ErrorCodes.CurrencyRequired);
        result.Errors.Should().ContainKey("currencyCode");
    }

    [Fact]
    public async Task A_component_must_be_at_the_same_site_as_its_assembly()
    {
        var harness = new AssetTestHarness();
        var phoenix = harness.GivenSite("PHX");
        var dallas = harness.GivenSite("DAL");
        var category = harness.GivenCategory("CHILLER");
        var dallasChiller = harness.GivenAsset(dallas, category, "DAL-CH-0001");
        harness.ActingGlobally();

        var result = await harness.Assets.CreateAsync(NewAsset(phoenix, category) with { ParentAssetId = dallasChiller.Id });

        result.Code.Should().Be(ErrorCodes.InvalidParentAsset);
    }

    // -----------------------------------------------------------------
    // Scope on reads
    // -----------------------------------------------------------------

    [Fact]
    public async Task An_asset_outside_your_scope_looks_like_it_does_not_exist()
    {
        var harness = new AssetTestHarness();
        var phoenix = harness.GivenSite("PHX");
        var dallas = harness.GivenSite("DAL");
        var category = harness.GivenCategory("CHILLER");
        var dallasChiller = harness.GivenAsset(dallas, category, "DAL-CH-0001");
        harness.ActingAt(phoenix);

        var detail = await harness.Assets.GetByIdAsync(dallasChiller.Id);
        var history = await harness.Assets.GetHistoryAsync(dallasChiller.Id);

        detail.Code.Should().Be(ErrorCodes.AssetNotFound);
        history.Code.Should().Be(ErrorCodes.AssetNotFound);
    }

    [Fact]
    public async Task The_register_lists_only_assets_at_your_sites()
    {
        var harness = new AssetTestHarness();
        var phoenix = harness.GivenSite("PHX");
        var dallas = harness.GivenSite("DAL");
        var category = harness.GivenCategory("CHILLER");
        harness.GivenAsset(phoenix, category, "PHX-CH-0001");
        harness.GivenAsset(dallas, category, "DAL-CH-0001");
        harness.ActingAt(phoenix);

        var page = await harness.Assets.SearchAsync(new AssetSearchQuery());
        var dallasOnly = await harness.Assets.SearchAsync(new AssetSearchQuery { SiteId = dallas.Id });

        page.Value!.Items.Select(a => a.AssetTag).Should().Equal("PHX-CH-0001");
        dallasOnly.Value!.TotalCount.Should().Be(0, "filtering by a site you cannot see yields nothing rather than an error");
    }

    [Fact]
    public async Task Global_scope_sees_every_site()
    {
        var harness = new AssetTestHarness();
        var category = harness.GivenCategory("CHILLER");
        harness.GivenAsset(harness.GivenSite("PHX"), category, "PHX-CH-0001");
        harness.GivenAsset(harness.GivenSite("DAL"), category, "DAL-CH-0001");
        harness.ActingGlobally();

        var page = await harness.Assets.SearchAsync(new AssetSearchQuery());

        page.Value!.TotalCount.Should().Be(2);
    }

    [Fact]
    public async Task A_category_filter_includes_everything_beneath_it()
    {
        var harness = new AssetTestHarness();
        var site = harness.GivenSite("PHX");
        var hvac = harness.GivenCategory("HVAC");
        var chiller = harness.GivenCategory("CHILLER", hvac);
        var lifts = harness.GivenCategory("LIFT");
        harness.GivenAsset(site, chiller, "PHX-CH-0001");
        harness.GivenAsset(site, hvac, "PHX-AHU-0001");
        harness.GivenAsset(site, lifts, "PHX-LF-0001");
        harness.ActingAt(site);

        var page = await harness.Assets.SearchAsync(new AssetSearchQuery { CategoryId = hvac.Id });

        page.Value!.Items.Select(a => a.AssetTag).Should().BeEquivalentTo("PHX-CH-0001", "PHX-AHU-0001");
    }

    [Fact]
    public async Task Retired_assets_are_left_out_of_the_register_unless_asked_for()
    {
        var harness = new AssetTestHarness();
        var site = harness.GivenSite("PHX");
        var category = harness.GivenCategory("CHILLER");
        harness.GivenAsset(site, category, "PHX-CH-0001");
        harness.GivenAsset(site, category, "PHX-CH-0002", AssetStatus.Retired);
        harness.ActingAt(site);

        var standard = await harness.Assets.SearchAsync(new AssetSearchQuery());
        var withRetired = await harness.Assets.SearchAsync(new AssetSearchQuery { IncludeRetired = true });
        var onlyRetired = await harness.Assets.SearchAsync(new AssetSearchQuery { Status = AssetStatus.Retired });

        standard.Value!.TotalCount.Should().Be(1);
        withRetired.Value!.TotalCount.Should().Be(2);
        onlyRetired.Value!.Items.Single().AssetTag.Should().Be("PHX-CH-0002");
    }

    // -----------------------------------------------------------------
    // Editing
    // -----------------------------------------------------------------

    [Fact]
    public async Task An_edit_records_which_fields_changed()
    {
        var harness = new AssetTestHarness();
        var site = harness.GivenSite("PHX");
        var category = harness.GivenCategory("CHILLER");
        var asset = harness.GivenAsset(site, category, "PHX-CH-0001");
        harness.ActingAt(site);

        var result = await harness.Assets.UpdateAsync(asset.Id, EditOf(asset, b => b.Manufacturer = "Trane"));

        result.Value!.Manufacturer.Should().Be("Trane");
        var updated = harness.EventsFor(asset).Single();
        updated.EventType.Should().Be(AssetLifecycleEventType.Updated);
        updated.Details.Should().Contain("manufacturer");
    }

    [Fact]
    public async Task Saving_without_changing_anything_writes_no_history()
    {
        var harness = new AssetTestHarness();
        var site = harness.GivenSite("PHX");
        var category = harness.GivenCategory("CHILLER");
        var asset = harness.GivenAsset(site, category, "PHX-CH-0001");
        harness.ActingAt(site);

        var result = await harness.Assets.UpdateAsync(asset.Id, EditOf(asset));

        result.Succeeded.Should().BeTrue();
        harness.EventsFor(asset).Should().BeEmpty();
    }

    [Fact]
    public async Task An_edit_from_a_stale_copy_is_refused()
    {
        var harness = new AssetTestHarness();
        var site = harness.GivenSite("PHX");
        var category = harness.GivenCategory("CHILLER");
        var asset = harness.GivenAsset(site, category, "PHX-CH-0001");
        asset.Version = 42;
        harness.ActingAt(site);

        var result = await harness.Assets.UpdateAsync(asset.Id, EditOf(asset) with { Version = 41 });

        result.Code.Should().Be(ErrorCodes.ConcurrentUpdate);
    }

    [Fact]
    public async Task An_edit_passes_the_loaded_version_on_for_the_database_to_check()
    {
        var harness = new AssetTestHarness();
        var site = harness.GivenSite("PHX");
        var category = harness.GivenCategory("CHILLER");
        var asset = harness.GivenAsset(site, category, "PHX-CH-0001");
        asset.Version = 7;
        harness.ActingAt(site);

        await harness.Assets.UpdateAsync(asset.Id, EditOf(asset, b => b.Name = "Chiller one"));

        harness.AssetStore.ExpectedVersions[asset.Id].Should().Be(7u);
    }

    [Fact]
    public async Task An_asset_cannot_become_a_component_of_its_own_component()
    {
        var harness = new AssetTestHarness();
        var site = harness.GivenSite("PHX");
        var category = harness.GivenCategory("CHILLER");
        var chiller = harness.GivenAsset(site, category, "PHX-CH-0001");
        var compressor = harness.GivenAsset(site, category, "PHX-CMP-0001", parent: chiller);
        var motor = harness.GivenAsset(site, category, "PHX-MTR-0001", parent: compressor);
        harness.ActingAt(site);

        var result = await harness.Assets.UpdateAsync(chiller.Id, EditOf(chiller, b => b.ParentAssetId = motor.Id));

        result.Code.Should().Be(ErrorCodes.InvalidParentAsset);
        chiller.ParentAssetId.Should().BeNull();
    }

    [Fact]
    public async Task A_retired_asset_is_read_only()
    {
        var harness = new AssetTestHarness();
        var site = harness.GivenSite("PHX");
        var category = harness.GivenCategory("CHILLER");
        var asset = harness.GivenAsset(site, category, "PHX-CH-0001", AssetStatus.Retired);
        harness.ActingAt(site);

        var edit = await harness.Assets.UpdateAsync(asset.Id, EditOf(asset, b => b.Name = "Renamed"));
        var status = await harness.Assets.ChangeStatusAsync(asset.Id, new ChangeAssetStatusRequest { Status = AssetStatus.InService });

        edit.Code.Should().Be(ErrorCodes.AssetIsRetired);
        status.Code.Should().Be(ErrorCodes.AssetIsRetired);
    }

    // -----------------------------------------------------------------
    // Status
    // -----------------------------------------------------------------

    [Fact]
    public async Task Leaving_planned_for_the_first_time_commissions_the_asset()
    {
        var harness = new AssetTestHarness();
        var site = harness.GivenSite("PHX");
        var category = harness.GivenCategory("CHILLER");
        var asset = harness.GivenAsset(site, category, "PHX-CH-0001", AssetStatus.Planned);
        harness.ActingAt(site);

        var result = await harness.Assets.ChangeStatusAsync(asset.Id, new ChangeAssetStatusRequest { Status = AssetStatus.InService });

        result.Value!.CommissionedOn.Should().Be(DateOnly.FromDateTime(harness.Clock.UtcNow));
        var commissioned = harness.EventsFor(asset).Single();
        commissioned.EventType.Should().Be(AssetLifecycleEventType.Commissioned);
        commissioned.FromStatus.Should().Be(AssetStatus.Planned);
        commissioned.ToStatus.Should().Be(AssetStatus.InService);
    }

    [Fact]
    public async Task The_status_endpoint_does_not_retire()
    {
        var harness = new AssetTestHarness();
        var site = harness.GivenSite("PHX");
        var category = harness.GivenCategory("CHILLER");
        var asset = harness.GivenAsset(site, category, "PHX-CH-0001");
        harness.ActingAt(site);

        var result = await harness.Assets.ChangeStatusAsync(asset.Id, new ChangeAssetStatusRequest { Status = AssetStatus.Retired });

        result.Status.Should().Be(ResultStatus.ValidationFailed);
        result.Code.Should().Be(ErrorCodes.InvalidStatusTransition);
        asset.Status.Should().Be(AssetStatus.InService);
    }

    // -----------------------------------------------------------------
    // Moves
    // -----------------------------------------------------------------

    [Fact]
    public async Task Moving_within_a_site_is_a_relocation()
    {
        var harness = new AssetTestHarness();
        var site = harness.GivenSite("PHX");
        var category = harness.GivenCategory("CHILLER");
        var plantRoom = harness.GivenLocation(site, "PLANT");
        var asset = harness.GivenAsset(site, category, "PHX-CH-0001");
        harness.ActingAt(site);

        var result = await harness.Assets.MoveAsync(asset.Id, new MoveAssetRequest { SiteId = site.Id, LocationId = plantRoom.Id });

        result.Value!.LocationId.Should().Be(plantRoom.Id);
        harness.EventsFor(asset).Single().EventType.Should().Be(AssetLifecycleEventType.Relocated);
        harness.Audited(AuditEvents.AssetTransferred).Should().BeFalse();
    }

    [Fact]
    public async Task Moving_to_another_site_is_a_transfer_and_is_audited()
    {
        var harness = new AssetTestHarness();
        var phoenix = harness.GivenSite("PHX");
        var dallas = harness.GivenSite("DAL");
        var category = harness.GivenCategory("CHILLER");
        var phoenixRoom = harness.GivenLocation(phoenix, "PLANT");
        var asset = harness.GivenAsset(phoenix, category, "PHX-CH-0001", location: phoenixRoom);
        harness.ActingAt(phoenix, dallas);

        var result = await harness.Assets.MoveAsync(asset.Id, new MoveAssetRequest { SiteId = dallas.Id });

        result.Value!.SiteId.Should().Be(dallas.Id);
        result.Value.LocationId.Should().BeNull("a location in the old site cannot come along");

        var transfer = harness.EventsFor(asset).Single();
        transfer.EventType.Should().Be(AssetLifecycleEventType.Transferred);
        transfer.FromSiteId.Should().Be(phoenix.Id);
        transfer.ToSiteId.Should().Be(dallas.Id);
        transfer.FromLocationId.Should().Be(phoenixRoom.Id);
        harness.Audited(AuditEvents.AssetTransferred).Should().BeTrue();
    }

    [Fact]
    public async Task Transferring_to_a_site_outside_your_scope_is_forbidden()
    {
        var harness = new AssetTestHarness();
        var phoenix = harness.GivenSite("PHX");
        var dallas = harness.GivenSite("DAL");
        var category = harness.GivenCategory("CHILLER");
        var asset = harness.GivenAsset(phoenix, category, "PHX-CH-0001");
        harness.ActingAt(phoenix);

        var result = await harness.Assets.MoveAsync(asset.Id, new MoveAssetRequest { SiteId = dallas.Id });

        result.Code.Should().Be(ErrorCodes.SiteOutOfScope);
        asset.SiteId.Should().Be(phoenix.Id);
    }

    [Fact]
    public async Task An_assembly_with_working_components_cannot_be_transferred_on_its_own()
    {
        var harness = new AssetTestHarness();
        var phoenix = harness.GivenSite("PHX");
        var dallas = harness.GivenSite("DAL");
        var category = harness.GivenCategory("CHILLER");
        var chiller = harness.GivenAsset(phoenix, category, "PHX-CH-0001");
        var compressor = harness.GivenAsset(phoenix, category, "PHX-CMP-0001", parent: chiller);
        harness.ActingGlobally();

        var assembly = await harness.Assets.MoveAsync(chiller.Id, new MoveAssetRequest { SiteId = dallas.Id });
        var component = await harness.Assets.MoveAsync(compressor.Id, new MoveAssetRequest { SiteId = dallas.Id });

        assembly.Code.Should().Be(ErrorCodes.HasActiveComponents);
        component.Code.Should().Be(ErrorCodes.InvalidParentAsset);
    }

    [Fact]
    public async Task Moving_an_asset_to_where_it_already_is_changes_nothing()
    {
        var harness = new AssetTestHarness();
        var site = harness.GivenSite("PHX");
        var category = harness.GivenCategory("CHILLER");
        var asset = harness.GivenAsset(site, category, "PHX-CH-0001");
        harness.ActingAt(site);

        var result = await harness.Assets.MoveAsync(asset.Id, new MoveAssetRequest { SiteId = site.Id });

        result.Code.Should().Be(ErrorCodes.NoChange);
        harness.EventsFor(asset).Should().BeEmpty();
    }

    // -----------------------------------------------------------------
    // Retirement and disposal
    // -----------------------------------------------------------------

    [Fact]
    public async Task Retiring_records_the_reason_and_the_date()
    {
        var harness = new AssetTestHarness();
        var site = harness.GivenSite("PHX");
        var category = harness.GivenCategory("CHILLER");
        var asset = harness.GivenAsset(site, category, "PHX-CH-0001");
        harness.ActingAt(site);

        var result = await harness.Assets.RetireAsync(asset.Id, new RetireAssetRequest { Reason = "  End of life  " });

        result.Value!.Status.Should().Be(AssetStatus.Retired);
        result.Value.RetiredAtUtc.Should().Be(harness.Clock.UtcNow);
        result.Value.RetirementReason.Should().Be("End of life");
        harness.EventsFor(asset).Single().EventType.Should().Be(AssetLifecycleEventType.Retired);
        harness.Audited(AuditEvents.AssetRetired).Should().BeTrue();
    }

    [Fact]
    public async Task An_assembly_cannot_be_retired_while_its_components_are_in_service()
    {
        var harness = new AssetTestHarness();
        var site = harness.GivenSite("PHX");
        var category = harness.GivenCategory("CHILLER");
        var chiller = harness.GivenAsset(site, category, "PHX-CH-0001");
        harness.GivenAsset(site, category, "PHX-CMP-0001", parent: chiller);
        harness.ActingAt(site);

        var result = await harness.Assets.RetireAsync(chiller.Id, new RetireAssetRequest());

        result.Code.Should().Be(ErrorCodes.HasActiveComponents);
        chiller.Status.Should().Be(AssetStatus.InService);
    }

    [Fact]
    public async Task Retiring_twice_is_a_conflict()
    {
        var harness = new AssetTestHarness();
        var site = harness.GivenSite("PHX");
        var category = harness.GivenCategory("CHILLER");
        var asset = harness.GivenAsset(site, category, "PHX-CH-0001", AssetStatus.Retired);
        harness.ActingAt(site);

        var result = await harness.Assets.RetireAsync(asset.Id, new RetireAssetRequest());

        result.Code.Should().Be(ErrorCodes.AssetAlreadyRetired);
    }

    [Fact]
    public async Task Disposing_of_an_asset_in_service_retires_it_on_the_way()
    {
        var harness = new AssetTestHarness();
        var site = harness.GivenSite("PHX");
        var category = harness.GivenCategory("CHILLER");
        var asset = harness.GivenAsset(site, category, "PHX-CH-0001");
        harness.ActingAt(site);

        var result = await harness.Assets.DisposeAsync(asset.Id, new RetireAssetRequest { Reason = "Scrapped" });

        result.Value!.Status.Should().Be(AssetStatus.Disposed);
        result.Value.RetiredAtUtc.Should().NotBeNull();
        result.Value.DisposedAtUtc.Should().NotBeNull();
        harness.EventsFor(asset).Select(e => e.EventType)
            .Should().Equal(AssetLifecycleEventType.Retired, AssetLifecycleEventType.Disposed);
    }

    [Fact]
    public async Task The_history_is_newest_first()
    {
        var harness = new AssetTestHarness();
        var site = harness.GivenSite("PHX");
        var category = harness.GivenCategory("CHILLER");
        harness.ActingAt(site);

        var created = await harness.Assets.CreateAsync(NewAsset(site, category));
        harness.Clock.Advance(TimeSpan.FromDays(1));
        await harness.Assets.ChangeStatusAsync(created.Value!.Id, new ChangeAssetStatusRequest { Status = AssetStatus.InService });
        harness.Clock.Advance(TimeSpan.FromDays(1));
        await harness.Assets.RetireAsync(created.Value.Id, new RetireAssetRequest());

        var history = await harness.Assets.GetHistoryAsync(created.Value.Id);

        history.Value!.Select(e => e.EventType).Should().Equal(
            AssetLifecycleEventType.Retired,
            AssetLifecycleEventType.Commissioned,
            AssetLifecycleEventType.Registered);
    }
}

/// <summary>Builds an edit request that starts as an exact copy of the asset.</summary>
public sealed class UpdateAssetRequestBuilder
{
    private readonly Asset _asset;

    public UpdateAssetRequestBuilder(Asset asset)
    {
        _asset = asset;
        Name = asset.Name;
        Manufacturer = asset.Manufacturer;
        ParentAssetId = asset.ParentAssetId;
    }

    public string Name { get; set; }

    public string? Manufacturer { get; set; }

    public Guid? ParentAssetId { get; set; }

    public UpdateAssetRequest Build() => new()
    {
        AssetTag = _asset.AssetTag,
        Name = Name,
        Description = _asset.Description,
        CategoryId = _asset.CategoryId,
        ParentAssetId = ParentAssetId,
        Criticality = _asset.Criticality,
        Manufacturer = Manufacturer,
        Model = _asset.Model,
        SerialNumber = _asset.SerialNumber,
        Barcode = _asset.Barcode,
        PurchaseDate = _asset.PurchaseDate,
        PurchaseCost = _asset.PurchaseCost,
        CurrencyCode = _asset.CurrencyCode,
        CommissionedOn = _asset.CommissionedOn,
        WarrantyExpiresOn = _asset.WarrantyExpiresOn,
        ExpectedLifeMonths = _asset.ExpectedLifeMonths,
        Notes = _asset.Notes,
        Version = _asset.Version
    };
}
