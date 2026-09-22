using InfraSphere.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InfraSphere.Infrastructure.Persistence.Configurations;

// Compliance obligations with their evidence, and the space model on top of locations.

public sealed class ComplianceObligationConfiguration : IEntityTypeConfiguration<ComplianceObligation>
{
    public void Configure(EntityTypeBuilder<ComplianceObligation> builder)
    {
        builder.ToTable("compliance_obligations", t =>
        {
            t.HasCheckConstraint("ck_compliance_obligations_interval_unit_range", "interval_unit BETWEEN 0 AND 3");
            t.HasCheckConstraint("ck_compliance_obligations_interval_positive", "interval_value > 0");
            t.HasCheckConstraint("ck_compliance_obligations_last_outcome_range", "last_outcome IS NULL OR last_outcome BETWEEN 0 AND 2");
            t.HasCheckConstraint("ck_compliance_obligations_outcome_has_date", "(last_outcome IS NULL) = (last_performed_on IS NULL)");
        });

        builder.HasKey(o => o.Id).HasName("pk_compliance_obligations");

        builder.Property(o => o.Id).HasColumnName("id");
        builder.Property(o => o.Code).HasColumnName("code").HasMaxLength(64).IsRequired();
        builder.Property(o => o.Title).HasColumnName("title").HasMaxLength(200).IsRequired();
        builder.Property(o => o.Description).HasColumnName("description").HasMaxLength(4000);
        builder.Property(o => o.Regime).HasColumnName("regime").HasMaxLength(100).IsRequired();
        builder.Property(o => o.Reference).HasColumnName("reference").HasMaxLength(200);
        builder.Property(o => o.SiteId).HasColumnName("site_id");
        builder.Property(o => o.AssetId).HasColumnName("asset_id");
        builder.Property(o => o.OwnerUserId).HasColumnName("owner_user_id");
        builder.Property(o => o.IntervalUnit).HasColumnName("interval_unit").HasConversion<short>();
        builder.Property(o => o.IntervalValue).HasColumnName("interval_value");
        builder.Property(o => o.NextDueOn).HasColumnName("next_due_on");
        builder.Property(o => o.LastOutcome).HasColumnName("last_outcome").HasConversion<short?>();
        builder.Property(o => o.LastPerformedOn).HasColumnName("last_performed_on");
        builder.Property(o => o.IsActive).HasColumnName("is_active");
        builder.Property(o => o.CreatedAtUtc).HasColumnName("created_at_utc");
        builder.Property(o => o.UpdatedAtUtc).HasColumnName("updated_at_utc");

        builder.HasOne(o => o.Site).WithMany().HasForeignKey(o => o.SiteId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_compliance_obligations_site");
        builder.HasOne(o => o.Asset).WithMany().HasForeignKey(o => o.AssetId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_compliance_obligations_asset");
        builder.HasOne(o => o.OwnerUser).WithMany().HasForeignKey(o => o.OwnerUserId)
            .OnDelete(DeleteBehavior.SetNull).HasConstraintName("fk_compliance_obligations_owner");

        builder.HasIndex(o => o.Code).IsUnique().HasDatabaseName("ix_compliance_obligations_code");
        // The register's question: what is due, where, soonest first.
        builder.HasIndex(o => new { o.SiteId, o.NextDueOn }).HasDatabaseName("ix_compliance_obligations_site_id_next_due_on");
        builder.HasIndex(o => o.AssetId).HasDatabaseName("ix_compliance_obligations_asset_id");
        builder.HasIndex(o => o.OwnerUserId).HasDatabaseName("ix_compliance_obligations_owner_user_id");
    }
}

public sealed class ComplianceAttestationConfiguration : IEntityTypeConfiguration<ComplianceAttestation>
{
    public void Configure(EntityTypeBuilder<ComplianceAttestation> builder)
    {
        builder.ToTable("compliance_attestations", t => t.HasCheckConstraint("ck_compliance_attestations_outcome_range", "outcome BETWEEN 0 AND 2"));
        builder.HasKey(a => a.Id).HasName("pk_compliance_attestations");

        builder.Property(a => a.Id).HasColumnName("id");
        builder.Property(a => a.ObligationId).HasColumnName("obligation_id");
        builder.Property(a => a.PerformedOn).HasColumnName("performed_on");
        builder.Property(a => a.Outcome).HasColumnName("outcome").HasConversion<short>();
        builder.Property(a => a.PerformedBy).HasColumnName("performed_by").HasMaxLength(200);
        builder.Property(a => a.EvidenceReference).HasColumnName("evidence_reference").HasMaxLength(200);
        builder.Property(a => a.Notes).HasColumnName("notes").HasMaxLength(4000);
        builder.Property(a => a.WorkOrderId).HasColumnName("work_order_id");
        builder.Property(a => a.AttestedByUserId).HasColumnName("attested_by_user_id");
        builder.Property(a => a.ActorEmail).HasColumnName("actor_email").HasMaxLength(256);
        builder.Property(a => a.AttestedAtUtc).HasColumnName("attested_at_utc");

        // Evidence is never deleted with its obligation; an obligation is deactivated instead.
        builder.HasOne(a => a.Obligation).WithMany(o => o.Attestations).HasForeignKey(a => a.ObligationId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_compliance_attestations_obligation");
        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(a => a.WorkOrderId)
            .OnDelete(DeleteBehavior.SetNull).HasConstraintName("fk_compliance_attestations_work_order");
        builder.HasOne(a => a.AttestedByUser).WithMany().HasForeignKey(a => a.AttestedByUserId)
            .OnDelete(DeleteBehavior.SetNull).HasConstraintName("fk_compliance_attestations_attested_by");

        builder.HasIndex(a => new { a.ObligationId, a.PerformedOn }).HasDatabaseName("ix_compliance_attestations_obligation_id_performed_on");
        builder.HasIndex(a => a.WorkOrderId).HasDatabaseName("ix_compliance_attestations_work_order_id");
        builder.HasIndex(a => a.AttestedByUserId).HasDatabaseName("ix_compliance_attestations_attested_by_user_id");
    }
}

public sealed class WorkspaceConfiguration : IEntityTypeConfiguration<Workspace>
{
    public void Configure(EntityTypeBuilder<Workspace> builder)
    {
        builder.ToTable("workspaces", t =>
        {
            t.HasCheckConstraint("ck_workspaces_type_range", "type BETWEEN 0 AND 4");
            t.HasCheckConstraint("ck_workspaces_capacity_positive", "capacity > 0");
        });

        builder.HasKey(w => w.Id).HasName("pk_workspaces");

        builder.Property(w => w.Id).HasColumnName("id");
        builder.Property(w => w.SiteId).HasColumnName("site_id");
        builder.Property(w => w.LocationId).HasColumnName("location_id");
        builder.Property(w => w.Code).HasColumnName("code").HasMaxLength(64).IsRequired();
        builder.Property(w => w.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
        builder.Property(w => w.Type).HasColumnName("type").HasConversion<short>();
        builder.Property(w => w.Capacity).HasColumnName("capacity");
        builder.Property(w => w.IsActive).HasColumnName("is_active");
        builder.Property(w => w.CreatedAtUtc).HasColumnName("created_at_utc");
        builder.Property(w => w.UpdatedAtUtc).HasColumnName("updated_at_utc");

        builder.HasOne(w => w.Site).WithMany().HasForeignKey(w => w.SiteId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_workspaces_site");

        // The location must be in the workspace's site — the same composite key as assets.
        builder.HasOne(w => w.Location).WithMany()
            .HasForeignKey(w => new { w.LocationId, w.SiteId })
            .HasPrincipalKey(l => new { l.Id, l.SiteId })
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_workspaces_location_same_site");

        builder.HasIndex(w => new { w.SiteId, w.Code }).IsUnique().HasDatabaseName("ix_workspaces_site_id_code");
        builder.HasIndex(w => new { w.LocationId, w.SiteId }).HasDatabaseName("ix_workspaces_location_id");
    }
}

public sealed class SpaceAllocationConfiguration : IEntityTypeConfiguration<SpaceAllocation>
{
    public void Configure(EntityTypeBuilder<SpaceAllocation> builder)
    {
        builder.ToTable("space_allocations", t =>
        {
            t.HasCheckConstraint("ck_space_allocations_dates_ordered", "ends_on IS NULL OR ends_on >= starts_on");
            t.HasCheckConstraint("ck_space_allocations_has_holder", "user_id IS NOT NULL OR team IS NOT NULL");
        });

        builder.HasKey(a => a.Id).HasName("pk_space_allocations");

        builder.Property(a => a.Id).HasColumnName("id");
        builder.Property(a => a.WorkspaceId).HasColumnName("workspace_id");
        builder.Property(a => a.UserId).HasColumnName("user_id");
        builder.Property(a => a.Team).HasColumnName("team").HasMaxLength(150);
        builder.Property(a => a.StartsOn).HasColumnName("starts_on");
        builder.Property(a => a.EndsOn).HasColumnName("ends_on");
        builder.Property(a => a.Notes).HasColumnName("notes").HasMaxLength(400);
        builder.Property(a => a.CreatedAtUtc).HasColumnName("created_at_utc");

        builder.HasOne(a => a.Workspace).WithMany(w => w.Allocations).HasForeignKey(a => a.WorkspaceId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_space_allocations_workspace");
        builder.HasOne(a => a.User).WithMany().HasForeignKey(a => a.UserId)
            .OnDelete(DeleteBehavior.SetNull).HasConstraintName("fk_space_allocations_user");

        builder.HasIndex(a => new { a.WorkspaceId, a.StartsOn }).HasDatabaseName("ix_space_allocations_workspace_id_starts_on");
        builder.HasIndex(a => a.UserId).HasDatabaseName("ix_space_allocations_user_id");
    }
}

public sealed class OccupancyReadingConfiguration : IEntityTypeConfiguration<OccupancyReading>
{
    public void Configure(EntityTypeBuilder<OccupancyReading> builder)
    {
        builder.ToTable("occupancy_readings", t =>
        {
            t.HasCheckConstraint("ck_occupancy_readings_occupants_non_negative", "occupants >= 0");
            t.HasCheckConstraint("ck_occupancy_readings_source_range", "source BETWEEN 0 AND 2");
        });

        builder.HasKey(r => r.Id).HasName("pk_occupancy_readings");

        builder.Property(r => r.Id).HasColumnName("id").ValueGeneratedOnAdd();
        builder.Property(r => r.SiteId).HasColumnName("site_id");
        builder.Property(r => r.LocationId).HasColumnName("location_id");
        builder.Property(r => r.ObservedAtUtc).HasColumnName("observed_at_utc");
        builder.Property(r => r.Occupants).HasColumnName("occupants");
        builder.Property(r => r.Source).HasColumnName("source").HasConversion<short>();
        builder.Property(r => r.RecordedByUserId).HasColumnName("recorded_by_user_id");
        builder.Property(r => r.CreatedAtUtc).HasColumnName("created_at_utc");

        builder.HasOne(r => r.Location).WithMany()
            .HasForeignKey(r => new { r.LocationId, r.SiteId })
            .HasPrincipalKey(l => new { l.Id, l.SiteId })
            .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_occupancy_readings_location_same_site");
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.RecordedByUserId)
            .OnDelete(DeleteBehavior.SetNull).HasConstraintName("fk_occupancy_readings_recorded_by");

        // A sensor delivering the same reading twice must not count twice.
        builder.HasIndex(r => new { r.LocationId, r.ObservedAtUtc }).IsUnique().HasDatabaseName("ix_occupancy_readings_location_id_observed_at");
        builder.HasIndex(r => new { r.SiteId, r.ObservedAtUtc }).HasDatabaseName("ix_occupancy_readings_site_id_observed_at");
        builder.HasIndex(r => r.RecordedByUserId).HasDatabaseName("ix_occupancy_readings_recorded_by_user_id");
    }
}
