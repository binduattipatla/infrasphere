using InfraSphere.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InfraSphere.Infrastructure.Persistence.Configurations;

// The asset master. Design reasoning, the relationship diagram and the decisions that
// were weighed are in docs/asset-master-design.md; db/schema.sql carries the same tables
// as DDL.
//
// Two conventions hold across every table here:
//   - No delete cascades into history. Assets, categories and locations are retired or
//     deactivated, never deleted, so those relationships are Restrict.
//   - No column defaults on enums or flags. A default that differs from the CLR default
//     makes EF omit the value on insert, which is how an inactive row gets saved active.

public sealed class AssetCategoryConfiguration : IEntityTypeConfiguration<AssetCategory>
{
    public void Configure(EntityTypeBuilder<AssetCategory> builder)
    {
        builder.ToTable("asset_categories", t =>
        {
            t.HasCheckConstraint("ck_asset_categories_depth_non_negative", "depth >= 0");
            t.HasCheckConstraint("ck_asset_categories_not_own_parent", "parent_category_id IS NULL OR parent_category_id <> id");
            t.HasCheckConstraint("ck_asset_categories_default_criticality_range", "default_criticality IS NULL OR default_criticality BETWEEN 0 AND 3");
            t.HasCheckConstraint("ck_asset_categories_expected_life_positive", "expected_life_months IS NULL OR expected_life_months > 0");
        });

        builder.HasKey(c => c.Id).HasName("pk_asset_categories");

        builder.Property(c => c.Id).HasColumnName("id");
        builder.Property(c => c.ParentCategoryId).HasColumnName("parent_category_id");
        builder.Property(c => c.Code).HasColumnName("code").HasMaxLength(32).IsRequired();
        builder.Property(c => c.Name).HasColumnName("name").HasMaxLength(150).IsRequired();
        builder.Property(c => c.Description).HasColumnName("description").HasMaxLength(400);
        builder.Property(c => c.Path).HasColumnName("path").HasMaxLength(400).IsRequired();
        builder.Property(c => c.Depth).HasColumnName("depth");
        builder.Property(c => c.DefaultCriticality).HasColumnName("default_criticality").HasConversion<short?>();
        builder.Property(c => c.ExpectedLifeMonths).HasColumnName("expected_life_months");
        builder.Property(c => c.IsActive).HasColumnName("is_active");
        builder.Property(c => c.CreatedAtUtc).HasColumnName("created_at_utc");
        builder.Property(c => c.UpdatedAtUtc).HasColumnName("updated_at_utc");

        builder.HasOne(c => c.Parent)
            .WithMany(c => c.Children)
            .HasForeignKey(c => c.ParentCategoryId)
            // A category with children cannot be deleted out from under them.
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_asset_categories_parent");

        builder.HasIndex(c => c.Code).IsUnique().HasDatabaseName("ix_asset_categories_code");

        // Unique, and the index "everything under HVAC" uses: path LIKE 'HVAC/%'.
        builder.HasIndex(c => c.Path).IsUnique().HasDatabaseName("ix_asset_categories_path");
        builder.HasIndex(c => c.ParentCategoryId).HasDatabaseName("ix_asset_categories_parent_category_id");
    }
}

public sealed class LocationConfiguration : IEntityTypeConfiguration<Location>
{
    public void Configure(EntityTypeBuilder<Location> builder)
    {
        builder.ToTable("locations", t =>
        {
            t.HasCheckConstraint("ck_locations_type_range", "type BETWEEN 0 AND 4");
            t.HasCheckConstraint("ck_locations_depth_non_negative", "depth >= 0");
            t.HasCheckConstraint("ck_locations_not_own_parent", "parent_location_id IS NULL OR parent_location_id <> id");
            t.HasCheckConstraint("ck_locations_gross_area_non_negative", "gross_area_sqft IS NULL OR gross_area_sqft >= 0");
        });

        builder.HasKey(l => l.Id).HasName("pk_locations");

        // (id, site_id) is redundant as a key — id alone is unique — and exists only to be
        // the target of composite foreign keys. Referencing both columns is what lets the
        // database guarantee a child location, or an asset, is in the same site as the
        // location it points at.
        builder.HasAlternateKey(l => new { l.Id, l.SiteId }).HasName("ak_locations_id_site_id");

        builder.Property(l => l.Id).HasColumnName("id");
        builder.Property(l => l.SiteId).HasColumnName("site_id");
        builder.Property(l => l.ParentLocationId).HasColumnName("parent_location_id");
        builder.Property(l => l.Type).HasColumnName("type").HasConversion<short>();
        builder.Property(l => l.Code).HasColumnName("code").HasMaxLength(64).IsRequired();
        builder.Property(l => l.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
        builder.Property(l => l.Path).HasColumnName("path").HasMaxLength(600).IsRequired();
        builder.Property(l => l.Depth).HasColumnName("depth");
        builder.Property(l => l.GrossAreaSqFt).HasColumnName("gross_area_sqft").HasPrecision(18, 2);
        builder.Property(l => l.IsActive).HasColumnName("is_active");
        builder.Property(l => l.CreatedAtUtc).HasColumnName("created_at_utc");
        builder.Property(l => l.UpdatedAtUtc).HasColumnName("updated_at_utc");

        builder.HasOne(l => l.Site)
            .WithMany()
            .HasForeignKey(l => l.SiteId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_locations_site");

        builder.HasOne(l => l.Parent)
            .WithMany(l => l.Children)
            .HasForeignKey(l => new { l.ParentLocationId, l.SiteId })
            .HasPrincipalKey(l => new { l.Id, l.SiteId })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_locations_parent_same_site");

        builder.HasIndex(l => new { l.SiteId, l.Code }).IsUnique().HasDatabaseName("ix_locations_site_id_code");
        builder.HasIndex(l => new { l.SiteId, l.Path }).IsUnique().HasDatabaseName("ix_locations_site_id_path");
        builder.HasIndex(l => new { l.ParentLocationId, l.SiteId }).HasDatabaseName("ix_locations_parent_location_id");
    }
}

public sealed class AssetConfiguration : IEntityTypeConfiguration<Asset>
{
    public void Configure(EntityTypeBuilder<Asset> builder)
    {
        builder.ToTable("assets", t =>
        {
            t.HasCheckConstraint("ck_assets_status_range", "status BETWEEN 0 AND 5");
            t.HasCheckConstraint("ck_assets_criticality_range", "criticality BETWEEN 0 AND 3");
            t.HasCheckConstraint("ck_assets_not_own_parent", "parent_asset_id IS NULL OR parent_asset_id <> id");
            t.HasCheckConstraint("ck_assets_purchase_cost_non_negative", "purchase_cost IS NULL OR purchase_cost >= 0");

            // A cost with no currency is a number nobody can add up.
            t.HasCheckConstraint("ck_assets_cost_has_currency", "purchase_cost IS NULL OR currency_code IS NOT NULL");
            t.HasCheckConstraint("ck_assets_expected_life_positive", "expected_life_months IS NULL OR expected_life_months > 0");

            // Status and its timestamps cannot disagree: retired or disposed means the
            // date is recorded, and a disposal date means the asset is disposed.
            t.HasCheckConstraint("ck_assets_retired_has_date", "status NOT IN (4, 5) OR retired_at_utc IS NOT NULL");
            t.HasCheckConstraint("ck_assets_disposed_has_date", "(status = 5) = (disposed_at_utc IS NOT NULL)");
        });

        builder.HasKey(a => a.Id).HasName("pk_assets");

        builder.Property(a => a.Id).HasColumnName("id");
        builder.Property(a => a.AssetTag).HasColumnName("asset_tag").HasMaxLength(64).IsRequired();
        builder.Property(a => a.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
        builder.Property(a => a.Description).HasColumnName("description").HasMaxLength(2000);
        builder.Property(a => a.CategoryId).HasColumnName("category_id");
        builder.Property(a => a.SiteId).HasColumnName("site_id");
        builder.Property(a => a.LocationId).HasColumnName("location_id");
        builder.Property(a => a.ParentAssetId).HasColumnName("parent_asset_id");
        builder.Property(a => a.Status).HasColumnName("status").HasConversion<short>();
        builder.Property(a => a.Criticality).HasColumnName("criticality").HasConversion<short>();
        builder.Property(a => a.Manufacturer).HasColumnName("manufacturer").HasMaxLength(150);
        builder.Property(a => a.Model).HasColumnName("model").HasMaxLength(150);
        builder.Property(a => a.SerialNumber).HasColumnName("serial_number").HasMaxLength(150);
        builder.Property(a => a.Barcode).HasColumnName("barcode").HasMaxLength(128);
        builder.Property(a => a.PurchaseDate).HasColumnName("purchase_date");
        builder.Property(a => a.PurchaseCost).HasColumnName("purchase_cost").HasPrecision(18, 2);
        builder.Property(a => a.CurrencyCode).HasColumnName("currency_code").HasMaxLength(3).IsFixedLength();
        builder.Property(a => a.CommissionedOn).HasColumnName("commissioned_on");
        builder.Property(a => a.WarrantyExpiresOn).HasColumnName("warranty_expires_on");
        builder.Property(a => a.ExpectedLifeMonths).HasColumnName("expected_life_months");
        builder.Property(a => a.RetiredAtUtc).HasColumnName("retired_at_utc");
        builder.Property(a => a.RetirementReason).HasColumnName("retirement_reason").HasMaxLength(400);
        builder.Property(a => a.DisposedAtUtc).HasColumnName("disposed_at_utc");
        builder.Property(a => a.Notes).HasColumnName("notes").HasMaxLength(4000);
        builder.Property(a => a.CreatedAtUtc).HasColumnName("created_at_utc");
        builder.Property(a => a.UpdatedAtUtc).HasColumnName("updated_at_utc");

        // Maps to PostgreSQL's xmin system column: it changes on every update, so it is a
        // row version with no column to maintain.
        builder.Property(a => a.Version).IsRowVersion();

        builder.Ignore(a => a.IsRetired);
        builder.Ignore(a => a.CanBeMaintained);

        builder.HasOne(a => a.Category)
            .WithMany(c => c.Assets)
            .HasForeignKey(a => a.CategoryId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_assets_category");

        builder.HasOne(a => a.Site)
            .WithMany()
            .HasForeignKey(a => a.SiteId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_assets_site");

        // Composite, against locations(id, site_id): an asset cannot be placed in a room
        // that belongs to a different site from the one it is registered at.
        builder.HasOne(a => a.Location)
            .WithMany(l => l.Assets)
            .HasForeignKey(a => new { a.LocationId, a.SiteId })
            .HasPrincipalKey(l => new { l.Id, l.SiteId })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_assets_location_same_site");

        builder.HasOne(a => a.ParentAsset)
            .WithMany(a => a.Components)
            .HasForeignKey(a => a.ParentAssetId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_assets_parent");

        builder.HasIndex(a => a.AssetTag).IsUnique().HasDatabaseName("ix_assets_asset_tag");

        // The register's default view: one site, filtered by status.
        builder.HasIndex(a => new { a.SiteId, a.Status }).HasDatabaseName("ix_assets_site_id_status");
        builder.HasIndex(a => a.CategoryId).HasDatabaseName("ix_assets_category_id");
        builder.HasIndex(a => new { a.LocationId, a.SiteId }).HasDatabaseName("ix_assets_location_id");
        builder.HasIndex(a => a.ParentAssetId).HasDatabaseName("ix_assets_parent_asset_id");

        // Not unique: two manufacturers can issue the same serial, and many assets have none.
        builder.HasIndex(a => a.SerialNumber).HasDatabaseName("ix_assets_serial_number");

        builder.HasIndex(a => a.Barcode)
            .IsUnique()
            .HasFilter("barcode IS NOT NULL")
            .HasDatabaseName("ix_assets_barcode");
    }
}

public sealed class AssetLifecycleEventConfiguration : IEntityTypeConfiguration<AssetLifecycleEvent>
{
    public void Configure(EntityTypeBuilder<AssetLifecycleEvent> builder)
    {
        builder.ToTable("asset_lifecycle_events", t =>
        {
            t.HasCheckConstraint("ck_asset_lifecycle_events_event_type_range", "event_type BETWEEN 0 AND 8");
            t.HasCheckConstraint("ck_asset_lifecycle_events_from_status_range", "from_status IS NULL OR from_status BETWEEN 0 AND 5");
            t.HasCheckConstraint("ck_asset_lifecycle_events_to_status_range", "to_status IS NULL OR to_status BETWEEN 0 AND 5");
        });

        builder.HasKey(e => e.Id).HasName("pk_asset_lifecycle_events");

        builder.Property(e => e.Id).HasColumnName("id").ValueGeneratedOnAdd();
        builder.Property(e => e.AssetId).HasColumnName("asset_id");
        builder.Property(e => e.EventType).HasColumnName("event_type").HasConversion<short>();
        builder.Property(e => e.OccurredAtUtc).HasColumnName("occurred_at_utc");
        builder.Property(e => e.PerformedByUserId).HasColumnName("performed_by_user_id");
        builder.Property(e => e.ActorEmail).HasColumnName("actor_email").HasMaxLength(256);
        builder.Property(e => e.FromSiteId).HasColumnName("from_site_id");
        builder.Property(e => e.ToSiteId).HasColumnName("to_site_id");
        builder.Property(e => e.FromLocationId).HasColumnName("from_location_id");
        builder.Property(e => e.ToLocationId).HasColumnName("to_location_id");
        builder.Property(e => e.FromStatus).HasColumnName("from_status").HasConversion<short?>();
        builder.Property(e => e.ToStatus).HasColumnName("to_status").HasConversion<short?>();
        builder.Property(e => e.Notes).HasColumnName("notes").HasMaxLength(2000);
        builder.Property(e => e.Details).HasColumnName("details").HasColumnType("jsonb");

        builder.HasOne(e => e.Asset)
            .WithMany(a => a.LifecycleEvents)
            .HasForeignKey(e => e.AssetId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_asset_lifecycle_events_asset");

        builder.HasOne(e => e.PerformedByUser)
            .WithMany()
            .HasForeignKey(e => e.PerformedByUserId)
            // The history outlives the account; actor_email keeps it readable.
            .OnDelete(DeleteBehavior.SetNull)
            .HasConstraintName("fk_asset_lifecycle_events_performed_by");

        builder.HasOne<Site>()
            .WithMany()
            .HasForeignKey(e => e.FromSiteId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_asset_lifecycle_events_from_site");

        builder.HasOne<Site>()
            .WithMany()
            .HasForeignKey(e => e.ToSiteId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_asset_lifecycle_events_to_site");

        builder.HasOne<Location>()
            .WithMany()
            .HasForeignKey(e => e.FromLocationId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_asset_lifecycle_events_from_location");

        builder.HasOne<Location>()
            .WithMany()
            .HasForeignKey(e => e.ToLocationId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_asset_lifecycle_events_to_location");

        // An asset's timeline, newest first, is the only way this table is read.
        builder.HasIndex(e => new { e.AssetId, e.OccurredAtUtc })
            .IsDescending(false, true)
            .HasDatabaseName("ix_asset_lifecycle_events_asset_id_occurred_at_utc");

        builder.HasIndex(e => e.PerformedByUserId).HasDatabaseName("ix_asset_lifecycle_events_performed_by_user_id");
        builder.HasIndex(e => e.FromSiteId).HasDatabaseName("ix_asset_lifecycle_events_from_site_id");
        builder.HasIndex(e => e.ToSiteId).HasDatabaseName("ix_asset_lifecycle_events_to_site_id");
        builder.HasIndex(e => e.FromLocationId).HasDatabaseName("ix_asset_lifecycle_events_from_location_id");
        builder.HasIndex(e => e.ToLocationId).HasDatabaseName("ix_asset_lifecycle_events_to_location_id");
    }
}

public sealed class AssetDocumentConfiguration : IEntityTypeConfiguration<AssetDocument>
{
    public void Configure(EntityTypeBuilder<AssetDocument> builder)
    {
        builder.ToTable("asset_documents", t =>
        {
            t.HasCheckConstraint("ck_asset_documents_document_type_range", "document_type BETWEEN 0 AND 5");
            t.HasCheckConstraint("ck_asset_documents_size_non_negative", "size_bytes >= 0");
        });

        builder.HasKey(d => d.Id).HasName("pk_asset_documents");

        builder.Property(d => d.Id).HasColumnName("id");
        builder.Property(d => d.AssetId).HasColumnName("asset_id");
        builder.Property(d => d.DocumentType).HasColumnName("document_type").HasConversion<short>();
        builder.Property(d => d.Title).HasColumnName("title").HasMaxLength(200).IsRequired();
        builder.Property(d => d.FileName).HasColumnName("file_name").HasMaxLength(260).IsRequired();
        builder.Property(d => d.ContentType).HasColumnName("content_type").HasMaxLength(127).IsRequired();
        builder.Property(d => d.SizeBytes).HasColumnName("size_bytes");
        builder.Property(d => d.StorageKey).HasColumnName("storage_key").HasMaxLength(512).IsRequired();
        builder.Property(d => d.ValidUntil).HasColumnName("valid_until");
        builder.Property(d => d.UploadedByUserId).HasColumnName("uploaded_by_user_id");
        builder.Property(d => d.UploadedAtUtc).HasColumnName("uploaded_at_utc");

        builder.HasOne(d => d.Asset)
            .WithMany(a => a.Documents)
            .HasForeignKey(d => d.AssetId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_asset_documents_asset");

        builder.HasOne(d => d.UploadedByUser)
            .WithMany()
            .HasForeignKey(d => d.UploadedByUserId)
            .OnDelete(DeleteBehavior.SetNull)
            .HasConstraintName("fk_asset_documents_uploaded_by");

        builder.HasIndex(d => d.AssetId).HasDatabaseName("ix_asset_documents_asset_id");
        builder.HasIndex(d => d.StorageKey).IsUnique().HasDatabaseName("ix_asset_documents_storage_key");
        builder.HasIndex(d => d.UploadedByUserId).HasDatabaseName("ix_asset_documents_uploaded_by_user_id");

        // "Which certificates lapse in the next 30 days?" — only rows that can lapse.
        builder.HasIndex(d => d.ValidUntil)
            .HasFilter("valid_until IS NOT NULL")
            .HasDatabaseName("ix_asset_documents_valid_until");
    }
}

public sealed class AssetMeterConfiguration : IEntityTypeConfiguration<AssetMeter>
{
    public void Configure(EntityTypeBuilder<AssetMeter> builder)
    {
        builder.ToTable("asset_meters", t =>
            t.HasCheckConstraint("ck_asset_meters_meter_type_range", "meter_type BETWEEN 0 AND 1"));

        builder.HasKey(m => m.Id).HasName("pk_asset_meters");

        builder.Property(m => m.Id).HasColumnName("id");
        builder.Property(m => m.AssetId).HasColumnName("asset_id");
        builder.Property(m => m.Code).HasColumnName("code").HasMaxLength(32).IsRequired();
        builder.Property(m => m.Name).HasColumnName("name").HasMaxLength(150).IsRequired();
        builder.Property(m => m.Unit).HasColumnName("unit").HasMaxLength(32).IsRequired();
        builder.Property(m => m.MeterType).HasColumnName("meter_type").HasConversion<short>();
        builder.Property(m => m.IsActive).HasColumnName("is_active");
        builder.Property(m => m.CreatedAtUtc).HasColumnName("created_at_utc");
        builder.Property(m => m.UpdatedAtUtc).HasColumnName("updated_at_utc");

        builder.HasOne(m => m.Asset)
            .WithMany(a => a.Meters)
            .HasForeignKey(m => m.AssetId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_asset_meters_asset");

        builder.HasIndex(m => new { m.AssetId, m.Code }).IsUnique().HasDatabaseName("ix_asset_meters_asset_id_code");
    }
}

public sealed class MeterReadingConfiguration : IEntityTypeConfiguration<MeterReading>
{
    public void Configure(EntityTypeBuilder<MeterReading> builder)
    {
        builder.ToTable("meter_readings", t =>
        {
            t.HasCheckConstraint("ck_meter_readings_source_range", "source BETWEEN 0 AND 2");
            t.HasCheckConstraint("ck_meter_readings_value_non_negative", "reading_value >= 0");
        });

        builder.HasKey(r => r.Id).HasName("pk_meter_readings");

        builder.Property(r => r.Id).HasColumnName("id").ValueGeneratedOnAdd();
        builder.Property(r => r.MeterId).HasColumnName("meter_id");
        builder.Property(r => r.Value).HasColumnName("reading_value").HasPrecision(18, 4);
        builder.Property(r => r.ReadAtUtc).HasColumnName("read_at_utc");
        builder.Property(r => r.Source).HasColumnName("source").HasConversion<short>();
        builder.Property(r => r.RecordedByUserId).HasColumnName("recorded_by_user_id");
        builder.Property(r => r.Notes).HasColumnName("notes").HasMaxLength(400);
        builder.Property(r => r.CreatedAtUtc).HasColumnName("created_at_utc");

        builder.HasOne(r => r.Meter)
            .WithMany(m => m.Readings)
            .HasForeignKey(r => r.MeterId)
            // Readings are measurements of the meter and mean nothing without it. This is
            // the one cascade in the asset master.
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("fk_meter_readings_meter");

        builder.HasOne(r => r.RecordedByUser)
            .WithMany()
            .HasForeignKey(r => r.RecordedByUserId)
            .OnDelete(DeleteBehavior.SetNull)
            .HasConstraintName("fk_meter_readings_recorded_by");

        // Unique: one meter cannot have had two values at the same instant, and a re-sent
        // import must not double-count. Also serves "latest reading for this meter".
        builder.HasIndex(r => new { r.MeterId, r.ReadAtUtc })
            .IsUnique()
            .IsDescending(false, true)
            .HasDatabaseName("ix_meter_readings_meter_id_read_at_utc");

        builder.HasIndex(r => r.RecordedByUserId).HasDatabaseName("ix_meter_readings_recorded_by_user_id");
    }
}
