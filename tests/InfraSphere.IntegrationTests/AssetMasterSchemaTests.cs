using InfraSphere.Domain.Entities;
using InfraSphere.Domain.Enums;
using InfraSphere.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace InfraSphere.IntegrationTests;

/// <summary>
/// The asset master tables: that the relationships hold together, and that the database
/// itself refuses the states <c>docs/asset-master-design.md</c> says cannot exist.
/// </summary>
/// <remarks>
/// These go straight to the DbContext. There is no asset API yet; what is being verified
/// here is the schema the Sprint 2 services will be built on.
/// </remarks>
[Collection(ApiCollection.Name)]
public sealed class AssetMasterSchemaTests
{
    private readonly InfraSphereApiFactory _api;

    public AssetMasterSchemaTests(InfraSphereApiFactory api) => _api = api;

    // -----------------------------------------------------------------
    // The register as a whole
    // -----------------------------------------------------------------

    [Fact]
    public async Task An_asset_with_its_whole_graph_round_trips()
    {
        var site = await _api.GivenSiteAsync();
        var category = await GivenCategoryAsync();
        var room = await GivenLocationAsync(site.Id);
        var now = DateTime.UtcNow;
        var assetId = Guid.NewGuid();

        await _api.WithDbAsync(async db =>
        {
            var asset = NewAsset(site.Id, category.Id, room.Id);
            asset.Id = assetId;
            asset.Status = AssetStatus.InService;
            asset.Criticality = AssetCriticality.Critical;
            asset.Manufacturer = "Trane";
            asset.Model = "CVHF";
            asset.SerialNumber = "L21K04417";
            asset.PurchaseDate = new DateOnly(2024, 3, 14);
            asset.PurchaseCost = 184_500.50m;
            asset.CurrencyCode = "USD";
            asset.WarrantyExpiresOn = new DateOnly(2029, 3, 14);

            asset.LifecycleEvents.Add(new AssetLifecycleEvent
            {
                EventType = AssetLifecycleEventType.Commissioned,
                OccurredAtUtc = now,
                ActorEmail = "commissioning@integration.test",
                ToSiteId = site.Id,
                ToLocationId = room.Id,
                FromStatus = AssetStatus.Planned,
                ToStatus = AssetStatus.InService,
                Details = """{"witnessedBy":"Insurer"}"""
            });

            asset.Documents.Add(new AssetDocument
            {
                Id = Guid.NewGuid(),
                DocumentType = AssetDocumentType.Warranty,
                Title = "Manufacturer warranty",
                FileName = "warranty.pdf",
                ContentType = "application/pdf",
                SizeBytes = 482_113,
                StorageKey = $"assets/{assetId}/warranty-{Guid.NewGuid():N}.pdf",
                ValidUntil = new DateOnly(2029, 3, 14),
                UploadedAtUtc = now
            });

            var meter = new AssetMeter
            {
                Id = Guid.NewGuid(),
                Code = "RUN-HRS",
                Name = "Run hours",
                Unit = "h",
                MeterType = MeterType.Cumulative
            };
            meter.Readings.Add(new MeterReading { Value = 4120.5m, ReadAtUtc = now.AddDays(-30), Source = MeterReadingSource.Manual, CreatedAtUtc = now });
            meter.Readings.Add(new MeterReading { Value = 4388.25m, ReadAtUtc = now, Source = MeterReadingSource.Sensor, CreatedAtUtc = now });
            asset.Meters.Add(meter);

            db.Assets.Add(asset);
            await db.SaveChangesAsync();
        });

        await _api.WithDbAsync(async db =>
        {
            var asset = await db.Assets.AsNoTracking()
                .Include(a => a.Category)
                .Include(a => a.Site)
                .Include(a => a.Location)
                .Include(a => a.LifecycleEvents)
                .Include(a => a.Documents)
                .Include(a => a.Meters).ThenInclude(m => m.Readings)
                .AsSplitQuery()
                .SingleAsync(a => a.Id == assetId);

            asset.Category.Id.Should().Be(category.Id);
            asset.Site.Id.Should().Be(site.Id);
            asset.Location!.Id.Should().Be(room.Id);
            asset.Status.Should().Be(AssetStatus.InService);
            asset.Criticality.Should().Be(AssetCriticality.Critical);
            asset.PurchaseDate.Should().Be(new DateOnly(2024, 3, 14));
            asset.PurchaseCost.Should().Be(184_500.50m);
            asset.CurrencyCode.Should().Be("USD");
            asset.CreatedAtUtc.Should().BeCloseTo(now, TimeSpan.FromMinutes(1));
            asset.Version.Should().BeGreaterThan(0u);

            var commissioned = asset.LifecycleEvents.Should().ContainSingle().Subject;
            commissioned.Id.Should().BeGreaterThan(0);
            commissioned.ToStatus.Should().Be(AssetStatus.InService);
            commissioned.Details.Should().Contain("witnessedBy");

            asset.Documents.Should().ContainSingle().Which.ValidUntil.Should().Be(new DateOnly(2029, 3, 14));

            var runHours = asset.Meters.Should().ContainSingle().Subject;
            runHours.Readings.Select(r => r.Value).Should().BeEquivalentTo(new[] { 4120.5m, 4388.25m });
        });
    }

    [Fact]
    public async Task A_category_subtree_is_found_by_its_path_prefix()
    {
        var root = await GivenCategoryAsync();
        var child = await GivenCategoryAsync(root);
        var grandchild = await GivenCategoryAsync(child);
        var unrelated = await GivenCategoryAsync();

        grandchild.Path.Should().Be($"{root.Code}/{child.Code}/{grandchild.Code}");
        grandchild.Depth.Should().Be(2);

        await _api.WithDbAsync(async db =>
        {
            var prefix = root.Path + AssetCategory.PathSeparator;

            var subtree = await db.AssetCategories.AsNoTracking()
                .Where(c => c.Path == root.Path || c.Path.StartsWith(prefix))
                .Select(c => c.Id)
                .ToListAsync();

            subtree.Should().BeEquivalentTo(new[] { root.Id, child.Id, grandchild.Id });
            subtree.Should().NotContain(unrelated.Id);
        });
    }

    [Fact]
    public async Task Components_hang_off_their_parent_asset()
    {
        var site = await _api.GivenSiteAsync();
        var category = await GivenCategoryAsync();
        var chillerId = Guid.NewGuid();

        await _api.WithDbAsync(async db =>
        {
            var chiller = NewAsset(site.Id, category.Id);
            chiller.Id = chillerId;
            chiller.Components.Add(NewAsset(site.Id, category.Id));
            chiller.Components.Add(NewAsset(site.Id, category.Id));

            db.Assets.Add(chiller);
            await db.SaveChangesAsync();
        });

        await _api.WithDbAsync(async db =>
        {
            var components = await db.Assets.AsNoTracking().Where(a => a.ParentAssetId == chillerId).ToListAsync();
            components.Should().HaveCount(2);
        });
    }

    // -----------------------------------------------------------------
    // What the database refuses
    // -----------------------------------------------------------------

    [Fact]
    public async Task An_asset_cannot_be_placed_in_another_sites_location()
    {
        var phoenix = await _api.GivenSiteAsync();
        var dallas = await _api.GivenSiteAsync();
        var category = await GivenCategoryAsync();
        var roomInDallas = await GivenLocationAsync(dallas.Id);

        var act = () => SaveAsync(db => db.Assets.Add(NewAsset(phoenix.Id, category.Id, roomInDallas.Id)));

        await ShouldViolateAsync(act, PostgresErrorCodes.ForeignKeyViolation, "fk_assets_location_same_site");
    }

    [Fact]
    public async Task A_location_cannot_sit_under_a_parent_in_another_site()
    {
        var phoenix = await _api.GivenSiteAsync();
        var dallas = await _api.GivenSiteAsync();
        var buildingInDallas = await GivenLocationAsync(dallas.Id);

        var act = () => SaveAsync(db => db.Locations.Add(new Location
        {
            Id = Guid.NewGuid(),
            SiteId = phoenix.Id,
            ParentLocationId = buildingInDallas.Id,
            Type = LocationType.Floor,
            Code = "L01",
            Name = "Level 1",
            Path = $"{buildingInDallas.Code}/L01",
            Depth = 1
        }));

        await ShouldViolateAsync(act, PostgresErrorCodes.ForeignKeyViolation, "fk_locations_parent_same_site");
    }

    [Fact]
    public async Task Location_codes_are_unique_within_a_site_and_reusable_across_sites()
    {
        var phoenix = await _api.GivenSiteAsync();
        var dallas = await _api.GivenSiteAsync();

        await SaveAsync(db =>
        {
            db.Locations.Add(NewLocation(phoenix.Id, "B1"));
            db.Locations.Add(NewLocation(dallas.Id, "B1"));
        });

        var act = () => SaveAsync(db => db.Locations.Add(NewLocation(phoenix.Id, "B1")));

        await ShouldViolateAsync(act, PostgresErrorCodes.UniqueViolation, "ix_locations_site_id_code");
    }

    [Fact]
    public async Task Asset_tags_are_unique_across_the_estate()
    {
        var phoenix = await _api.GivenSiteAsync();
        var dallas = await _api.GivenSiteAsync();
        var category = await GivenCategoryAsync();
        var tag = $"TAG-{Guid.NewGuid():N}"[..24];

        await SaveAsync(db =>
        {
            var asset = NewAsset(phoenix.Id, category.Id);
            asset.AssetTag = tag;
            db.Assets.Add(asset);
        });

        var act = () => SaveAsync(db =>
        {
            var asset = NewAsset(dallas.Id, category.Id);
            asset.AssetTag = tag;
            db.Assets.Add(asset);
        });

        await ShouldViolateAsync(act, PostgresErrorCodes.UniqueViolation, "ix_assets_asset_tag");
    }

    [Fact]
    public async Task A_cost_without_a_currency_is_refused()
    {
        var site = await _api.GivenSiteAsync();
        var category = await GivenCategoryAsync();

        var act = () => SaveAsync(db =>
        {
            var asset = NewAsset(site.Id, category.Id);
            asset.PurchaseCost = 1200m;
            asset.CurrencyCode = null;
            db.Assets.Add(asset);
        });

        await ShouldViolateAsync(act, PostgresErrorCodes.CheckViolation, "ck_assets_cost_has_currency");
    }

    [Fact]
    public async Task Status_and_its_dates_cannot_disagree()
    {
        var site = await _api.GivenSiteAsync();
        var category = await GivenCategoryAsync();

        // Retired with no retirement date: set by hand, bypassing Asset.Retire.
        var retiredWithoutDate = () => SaveAsync(db =>
        {
            var asset = NewAsset(site.Id, category.Id);
            asset.Status = AssetStatus.Retired;
            db.Assets.Add(asset);
        });
        await ShouldViolateAsync(retiredWithoutDate, PostgresErrorCodes.CheckViolation, "ck_assets_retired_has_date");

        // A disposal date on an asset that is still in service.
        var dateWithoutDisposal = () => SaveAsync(db =>
        {
            var asset = NewAsset(site.Id, category.Id);
            asset.Status = AssetStatus.InService;
            asset.DisposedAtUtc = DateTime.UtcNow;
            db.Assets.Add(asset);
        });
        await ShouldViolateAsync(dateWithoutDisposal, PostgresErrorCodes.CheckViolation, "ck_assets_disposed_has_date");

        // Going through the entity keeps the two in step, and the database accepts it.
        await SaveAsync(db =>
        {
            var asset = NewAsset(site.Id, category.Id);
            asset.Status = AssetStatus.InService;
            asset.MarkDisposed(DateTime.UtcNow, "Beyond economic repair");
            db.Assets.Add(asset);
        });
    }

    [Fact]
    public async Task An_asset_with_history_cannot_be_deleted()
    {
        var site = await _api.GivenSiteAsync();
        var category = await GivenCategoryAsync();
        var assetId = Guid.NewGuid();

        await SaveAsync(db =>
        {
            var asset = NewAsset(site.Id, category.Id);
            asset.Id = assetId;
            asset.LifecycleEvents.Add(new AssetLifecycleEvent
            {
                EventType = AssetLifecycleEventType.Registered,
                OccurredAtUtc = DateTime.UtcNow,
                ToSiteId = site.Id
            });
            db.Assets.Add(asset);
        });

        // A raw DELETE, as an operator with database access might try. EF would refuse
        // this client-side; the point is that the database refuses it too.
        var act = () => _api.WithDbAsync(db =>
            db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM assets WHERE id = {assetId}"));

        (await act.Should().ThrowAsync<PostgresException>())
            .Which.ConstraintName.Should().Be("fk_asset_lifecycle_events_asset");

        // The same goes for the category and the site the asset depends on.
        var deleteCategory = () => _api.WithDbAsync(db =>
            db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM asset_categories WHERE id = {category.Id}"));
        (await deleteCategory.Should().ThrowAsync<PostgresException>())
            .Which.ConstraintName.Should().Be("fk_assets_category");

        var deleteSite = () => _api.WithDbAsync(db =>
            db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM sites WHERE id = {site.Id}"));
        (await deleteSite.Should().ThrowAsync<PostgresException>())
            .Which.SqlState.Should().BeOneOf(PostgresErrorCodes.ForeignKeyViolation, PostgresErrorCodes.RestrictViolation);
    }

    [Fact]
    public async Task A_meter_cannot_hold_two_readings_for_the_same_instant()
    {
        var site = await _api.GivenSiteAsync();
        var category = await GivenCategoryAsync();
        var meterId = Guid.NewGuid();
        var readAt = new DateTime(2026, 9, 1, 8, 0, 0, DateTimeKind.Utc);

        await SaveAsync(db =>
        {
            var asset = NewAsset(site.Id, category.Id);
            var meter = new AssetMeter { Id = meterId, Code = "KWH", Name = "Energy", Unit = "kWh", MeterType = MeterType.Cumulative };
            meter.Readings.Add(new MeterReading { Value = 100m, ReadAtUtc = readAt, CreatedAtUtc = DateTime.UtcNow });
            asset.Meters.Add(meter);
            db.Assets.Add(asset);
        });

        // An import sent twice must not double-count.
        var act = () => SaveAsync(db => db.MeterReadings.Add(new MeterReading
        {
            MeterId = meterId,
            Value = 100m,
            ReadAtUtc = readAt,
            Source = MeterReadingSource.Imported,
            CreatedAtUtc = DateTime.UtcNow
        }));

        await ShouldViolateAsync(act, PostgresErrorCodes.UniqueViolation, "ix_meter_readings_meter_id_read_at_utc");
    }

    [Fact]
    public async Task Two_people_editing_one_asset_do_not_silently_overwrite_each_other()
    {
        var site = await _api.GivenSiteAsync();
        var category = await GivenCategoryAsync();
        var assetId = Guid.NewGuid();

        await SaveAsync(db =>
        {
            var asset = NewAsset(site.Id, category.Id);
            asset.Id = assetId;
            db.Assets.Add(asset);
        });

        await using var firstScope = _api.Services.CreateAsyncScope();
        await using var secondScope = _api.Services.CreateAsyncScope();
        var first = firstScope.ServiceProvider.GetRequiredService<InfraSphereDbContext>();
        var second = secondScope.ServiceProvider.GetRequiredService<InfraSphereDbContext>();

        var firstCopy = await first.Assets.SingleAsync(a => a.Id == assetId);
        var secondCopy = await second.Assets.SingleAsync(a => a.Id == assetId);

        firstCopy.Name = "Renamed by the first editor";
        await first.SaveChangesAsync();

        secondCopy.Name = "Renamed by the second editor";
        Func<Task> act = () => second.SaveChangesAsync();

        await act.Should().ThrowAsync<DbUpdateConcurrencyException>();

        await _api.WithDbAsync(async db =>
            (await db.Assets.AsNoTracking().SingleAsync(a => a.Id == assetId)).Name.Should().Be("Renamed by the first editor"));
    }

    // -----------------------------------------------------------------
    // Builders
    // -----------------------------------------------------------------

    private Task SaveAsync(Action<InfraSphereDbContext> stage) =>
        _api.WithDbAsync(async db =>
        {
            stage(db);
            await db.SaveChangesAsync();
        });

    private static async Task ShouldViolateAsync(Func<Task> act, string sqlState, string constraintName)
    {
        var thrown = await act.Should().ThrowAsync<DbUpdateException>();
        var postgres = thrown.WithInnerException<PostgresException>().Which;

        postgres.SqlState.Should().Be(sqlState);
        postgres.ConstraintName.Should().Be(constraintName);
    }

    private static string Suffix() => Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

    private Task<AssetCategory> GivenCategoryAsync(AssetCategory? parent = null) =>
        _api.WithDbAsync(async db =>
        {
            var code = $"C{Suffix()}";
            var category = new AssetCategory
            {
                Id = Guid.NewGuid(),
                ParentCategoryId = parent?.Id,
                Code = code,
                Name = $"Category {code}",
                Path = AssetCategory.BuildPath(parent, code),
                Depth = parent is null ? 0 : parent.Depth + 1,
                DefaultCriticality = AssetCriticality.High,
                ExpectedLifeMonths = 240
            };

            db.AssetCategories.Add(category);
            await db.SaveChangesAsync();
            return category;
        });

    private Task<Location> GivenLocationAsync(Guid siteId) =>
        _api.WithDbAsync(async db =>
        {
            var location = NewLocation(siteId, $"L{Suffix()}");
            db.Locations.Add(location);
            await db.SaveChangesAsync();
            return location;
        });

    private static Location NewLocation(Guid siteId, string code) => new()
    {
        Id = Guid.NewGuid(),
        SiteId = siteId,
        Type = LocationType.Building,
        Code = code,
        Name = $"Building {code}",
        Path = code,
        Depth = 0
    };

    private static Asset NewAsset(Guid siteId, Guid categoryId, Guid? locationId = null) => new()
    {
        Id = Guid.NewGuid(),
        AssetTag = $"A-{Suffix()}{Suffix()}",
        Name = "Centrifugal chiller",
        CategoryId = categoryId,
        SiteId = siteId,
        LocationId = locationId
    };
}
