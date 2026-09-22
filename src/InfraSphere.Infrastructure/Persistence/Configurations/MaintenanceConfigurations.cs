using InfraSphere.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InfraSphere.Infrastructure.Persistence.Configurations;

// Maintenance: work orders, their checklists, logs and approvals, and the plans that
// raise preventive work. Same conventions as the asset master: snake_case spelled out,
// enums as smallint with CHECK constraints, nothing cascades into history except a
// work order's own child rows.

public sealed class WorkOrderConfiguration : IEntityTypeConfiguration<WorkOrder>
{
    public void Configure(EntityTypeBuilder<WorkOrder> builder)
    {
        builder.ToTable("work_orders", t =>
        {
            t.HasCheckConstraint("ck_work_orders_type_range", "type BETWEEN 0 AND 3");
            t.HasCheckConstraint("ck_work_orders_priority_range", "priority BETWEEN 0 AND 3");
            t.HasCheckConstraint("ck_work_orders_status_range", "status BETWEEN 0 AND 8");
            t.HasCheckConstraint("ck_work_orders_estimated_cost_non_negative", "estimated_cost IS NULL OR estimated_cost >= 0");
            t.HasCheckConstraint("ck_work_orders_cost_has_currency", "estimated_cost IS NULL OR currency_code IS NOT NULL");
            // A planned job always knows which plan and date raised it; a reactive one never claims to.
            t.HasCheckConstraint("ck_work_orders_plan_has_date", "(maintenance_plan_id IS NULL) = (planned_for IS NULL)");
            t.HasCheckConstraint("ck_work_orders_cancelled_has_date", "status <> 8 OR cancelled_at_utc IS NOT NULL");
            t.HasCheckConstraint("ck_work_orders_completed_has_date", "status NOT IN (5, 6, 7) OR completed_at_utc IS NOT NULL");
        });

        builder.HasKey(w => w.Id).HasName("pk_work_orders");

        builder.Property(w => w.Id).HasColumnName("id");
        builder.Property(w => w.Number).HasColumnName("number").UseIdentityAlwaysColumn();
        builder.Property(w => w.Type).HasColumnName("type").HasConversion<short>();
        builder.Property(w => w.Priority).HasColumnName("priority").HasConversion<short>();
        builder.Property(w => w.Status).HasColumnName("status").HasConversion<short>();
        builder.Property(w => w.Title).HasColumnName("title").HasMaxLength(200).IsRequired();
        builder.Property(w => w.Description).HasColumnName("description").HasMaxLength(4000);
        builder.Property(w => w.SiteId).HasColumnName("site_id");
        builder.Property(w => w.AssetId).HasColumnName("asset_id");
        builder.Property(w => w.LocationId).HasColumnName("location_id");
        builder.Property(w => w.RequestedByUserId).HasColumnName("requested_by_user_id");
        builder.Property(w => w.AssignedToUserId).HasColumnName("assigned_to_user_id");
        builder.Property(w => w.AssignedVendorId).HasColumnName("assigned_vendor_id");
        builder.Property(w => w.DueAtUtc).HasColumnName("due_at_utc");
        builder.Property(w => w.EstimatedCost).HasColumnName("estimated_cost").HasPrecision(18, 2);
        builder.Property(w => w.CurrencyCode).HasColumnName("currency_code").HasMaxLength(3).IsFixedLength();
        builder.Property(w => w.MaintenancePlanId).HasColumnName("maintenance_plan_id");
        builder.Property(w => w.PlannedFor).HasColumnName("planned_for");
        builder.Property(w => w.ServiceRequestId).HasColumnName("service_request_id");
        builder.Property(w => w.ApprovedAtUtc).HasColumnName("approved_at_utc");
        builder.Property(w => w.ApprovedByUserId).HasColumnName("approved_by_user_id");
        builder.Property(w => w.AssignedAtUtc).HasColumnName("assigned_at_utc");
        builder.Property(w => w.StartedAtUtc).HasColumnName("started_at_utc");
        builder.Property(w => w.CompletedAtUtc).HasColumnName("completed_at_utc");
        builder.Property(w => w.CompletedByUserId).HasColumnName("completed_by_user_id");
        builder.Property(w => w.CompletionNotes).HasColumnName("completion_notes").HasMaxLength(4000);
        builder.Property(w => w.VerifiedAtUtc).HasColumnName("verified_at_utc");
        builder.Property(w => w.VerifiedByUserId).HasColumnName("verified_by_user_id");
        builder.Property(w => w.ClosedAtUtc).HasColumnName("closed_at_utc");
        builder.Property(w => w.CancelledAtUtc).HasColumnName("cancelled_at_utc");
        builder.Property(w => w.CancellationReason).HasColumnName("cancellation_reason").HasMaxLength(400);
        builder.Property(w => w.CreatedAtUtc).HasColumnName("created_at_utc");
        builder.Property(w => w.UpdatedAtUtc).HasColumnName("updated_at_utc");
        builder.Property(w => w.Version).IsRowVersion();

        builder.Ignore(w => w.Reference);
        builder.Ignore(w => w.IsTerminal);
        builder.Ignore(w => w.IsEditable);
        builder.Ignore(w => w.IsOpen);

        builder.HasOne(w => w.Site).WithMany().HasForeignKey(w => w.SiteId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_work_orders_site");

        builder.HasOne(w => w.Asset).WithMany().HasForeignKey(w => w.AssetId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_work_orders_asset");

        // Same construction as assets: the location must be in the work order's site.
        builder.HasOne(w => w.Location).WithMany()
            .HasForeignKey(w => new { w.LocationId, w.SiteId })
            .HasPrincipalKey(l => new { l.Id, l.SiteId })
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_work_orders_location_same_site");

        builder.HasOne(w => w.RequestedByUser).WithMany().HasForeignKey(w => w.RequestedByUserId)
            .OnDelete(DeleteBehavior.SetNull).HasConstraintName("fk_work_orders_requested_by");

        builder.HasOne(w => w.AssignedToUser).WithMany().HasForeignKey(w => w.AssignedToUserId)
            .OnDelete(DeleteBehavior.SetNull).HasConstraintName("fk_work_orders_assigned_to");

        builder.HasOne(w => w.AssignedVendor).WithMany().HasForeignKey(w => w.AssignedVendorId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_work_orders_assigned_vendor");

        builder.HasOne<ServiceRequest>().WithMany().HasForeignKey(w => w.ServiceRequestId)
            .OnDelete(DeleteBehavior.SetNull).HasConstraintName("fk_work_orders_service_request");

        builder.HasOne<User>().WithMany().HasForeignKey(w => w.ApprovedByUserId)
            .OnDelete(DeleteBehavior.SetNull).HasConstraintName("fk_work_orders_approved_by");

        builder.HasOne<User>().WithMany().HasForeignKey(w => w.CompletedByUserId)
            .OnDelete(DeleteBehavior.SetNull).HasConstraintName("fk_work_orders_completed_by");

        builder.HasOne<User>().WithMany().HasForeignKey(w => w.VerifiedByUserId)
            .OnDelete(DeleteBehavior.SetNull).HasConstraintName("fk_work_orders_verified_by");

        builder.HasOne(w => w.MaintenancePlan).WithMany().HasForeignKey(w => w.MaintenancePlanId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_work_orders_maintenance_plan");

        builder.HasIndex(w => w.Number).IsUnique().HasDatabaseName("ix_work_orders_number");
        // The work queue's default view: one site, open statuses.
        builder.HasIndex(w => new { w.SiteId, w.Status }).HasDatabaseName("ix_work_orders_site_id_status");
        builder.HasIndex(w => new { w.AssignedToUserId, w.Status }).HasDatabaseName("ix_work_orders_assigned_to_status");
        builder.HasIndex(w => w.AssetId).HasDatabaseName("ix_work_orders_asset_id");
        builder.HasIndex(w => new { w.LocationId, w.SiteId }).HasDatabaseName("ix_work_orders_location_id");
        builder.HasIndex(w => w.RequestedByUserId).HasDatabaseName("ix_work_orders_requested_by_user_id");
        builder.HasIndex(w => w.ApprovedByUserId).HasDatabaseName("ix_work_orders_approved_by_user_id");
        builder.HasIndex(w => w.CompletedByUserId).HasDatabaseName("ix_work_orders_completed_by_user_id");
        builder.HasIndex(w => w.VerifiedByUserId).HasDatabaseName("ix_work_orders_verified_by_user_id");
        builder.HasIndex(w => w.AssignedVendorId).HasDatabaseName("ix_work_orders_assigned_vendor_id");
        builder.HasIndex(w => w.ServiceRequestId).HasDatabaseName("ix_work_orders_service_request_id");

        // What makes planned maintenance generation idempotent: one job per plan, asset
        // and due date, however many times the scheduler runs. A generated job always has
        // an asset, so the default NULLS DISTINCT never lets a duplicate through.
        builder.HasIndex(w => new { w.MaintenancePlanId, w.AssetId, w.PlannedFor })
            .IsUnique()
            .HasFilter("maintenance_plan_id IS NOT NULL")
            .HasDatabaseName("ix_work_orders_plan_asset_planned_for");
    }
}

public sealed class WorkOrderTaskConfiguration : IEntityTypeConfiguration<WorkOrderTask>
{
    public void Configure(EntityTypeBuilder<WorkOrderTask> builder)
    {
        builder.ToTable("work_order_tasks");
        builder.HasKey(t => t.Id).HasName("pk_work_order_tasks");

        builder.Property(t => t.Id).HasColumnName("id");
        builder.Property(t => t.WorkOrderId).HasColumnName("work_order_id");
        builder.Property(t => t.Sequence).HasColumnName("sequence");
        builder.Property(t => t.Description).HasColumnName("description").HasMaxLength(500).IsRequired();
        builder.Property(t => t.IsDone).HasColumnName("is_done");
        builder.Property(t => t.DoneAtUtc).HasColumnName("done_at_utc");
        builder.Property(t => t.DoneByUserId).HasColumnName("done_by_user_id");

        builder.HasOne(t => t.WorkOrder).WithMany(w => w.Tasks).HasForeignKey(t => t.WorkOrderId)
            .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_work_order_tasks_work_order");

        builder.HasOne<User>().WithMany().HasForeignKey(t => t.DoneByUserId)
            .OnDelete(DeleteBehavior.SetNull).HasConstraintName("fk_work_order_tasks_done_by");

        builder.HasIndex(t => new { t.WorkOrderId, t.Sequence }).HasDatabaseName("ix_work_order_tasks_work_order_id_sequence");
        builder.HasIndex(t => t.DoneByUserId).HasDatabaseName("ix_work_order_tasks_done_by_user_id");
    }
}

public sealed class WorkOrderLogConfiguration : IEntityTypeConfiguration<WorkOrderLog>
{
    public void Configure(EntityTypeBuilder<WorkOrderLog> builder)
    {
        builder.ToTable("work_order_logs", t =>
        {
            t.HasCheckConstraint("ck_work_order_logs_type_range", "type BETWEEN 0 AND 4");
            t.HasCheckConstraint("ck_work_order_logs_labour_positive", "labour_minutes IS NULL OR labour_minutes > 0");
            t.HasCheckConstraint("ck_work_order_logs_cost_non_negative", "cost IS NULL OR cost >= 0");
        });

        builder.HasKey(l => l.Id).HasName("pk_work_order_logs");

        builder.Property(l => l.Id).HasColumnName("id").ValueGeneratedOnAdd();
        builder.Property(l => l.WorkOrderId).HasColumnName("work_order_id");
        builder.Property(l => l.Type).HasColumnName("type").HasConversion<short>();
        builder.Property(l => l.CreatedAtUtc).HasColumnName("created_at_utc");
        builder.Property(l => l.CreatedByUserId).HasColumnName("created_by_user_id");
        builder.Property(l => l.ActorEmail).HasColumnName("actor_email").HasMaxLength(256);
        builder.Property(l => l.Notes).HasColumnName("notes").HasMaxLength(4000);
        builder.Property(l => l.LabourMinutes).HasColumnName("labour_minutes");
        builder.Property(l => l.PartDescription).HasColumnName("part_description").HasMaxLength(200);
        builder.Property(l => l.Quantity).HasColumnName("quantity").HasPrecision(18, 3);
        builder.Property(l => l.UnitCost).HasColumnName("unit_cost").HasPrecision(18, 2);
        builder.Property(l => l.Cost).HasColumnName("cost").HasPrecision(18, 2);
        builder.Property(l => l.FromStatus).HasColumnName("from_status").HasConversion<short?>();
        builder.Property(l => l.ToStatus).HasColumnName("to_status").HasConversion<short?>();

        // A work order's own log goes with it — but work orders are never deleted in the
        // application, so in practice this only matters for a hand-run data fix.
        builder.HasOne(l => l.WorkOrder).WithMany(w => w.Logs).HasForeignKey(l => l.WorkOrderId)
            .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_work_order_logs_work_order");

        builder.HasOne(l => l.CreatedByUser).WithMany().HasForeignKey(l => l.CreatedByUserId)
            .OnDelete(DeleteBehavior.SetNull).HasConstraintName("fk_work_order_logs_created_by");

        builder.HasIndex(l => new { l.WorkOrderId, l.CreatedAtUtc }).HasDatabaseName("ix_work_order_logs_work_order_id_created_at_utc");
        builder.HasIndex(l => l.CreatedByUserId).HasDatabaseName("ix_work_order_logs_created_by_user_id");
    }
}

public sealed class WorkOrderApprovalConfiguration : IEntityTypeConfiguration<WorkOrderApproval>
{
    public void Configure(EntityTypeBuilder<WorkOrderApproval> builder)
    {
        builder.ToTable("work_order_approvals", t =>
            t.HasCheckConstraint("ck_work_order_approvals_decision_range", "decision BETWEEN 0 AND 1"));

        builder.HasKey(a => a.Id).HasName("pk_work_order_approvals");

        builder.Property(a => a.Id).HasColumnName("id");
        builder.Property(a => a.WorkOrderId).HasColumnName("work_order_id");
        builder.Property(a => a.Decision).HasColumnName("decision").HasConversion<short>();
        builder.Property(a => a.Amount).HasColumnName("amount").HasPrecision(18, 2);
        builder.Property(a => a.Notes).HasColumnName("notes").HasMaxLength(2000);
        builder.Property(a => a.DecidedByUserId).HasColumnName("decided_by_user_id");
        builder.Property(a => a.ActorEmail).HasColumnName("actor_email").HasMaxLength(256);
        builder.Property(a => a.DecidedAtUtc).HasColumnName("decided_at_utc");

        builder.HasOne(a => a.WorkOrder).WithMany(w => w.Approvals).HasForeignKey(a => a.WorkOrderId)
            .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_work_order_approvals_work_order");

        builder.HasOne(a => a.DecidedByUser).WithMany().HasForeignKey(a => a.DecidedByUserId)
            .OnDelete(DeleteBehavior.SetNull).HasConstraintName("fk_work_order_approvals_decided_by");

        builder.HasIndex(a => a.WorkOrderId).HasDatabaseName("ix_work_order_approvals_work_order_id");
        builder.HasIndex(a => a.DecidedByUserId).HasDatabaseName("ix_work_order_approvals_decided_by_user_id");
    }
}

public sealed class MaintenancePlanConfiguration : IEntityTypeConfiguration<MaintenancePlan>
{
    public void Configure(EntityTypeBuilder<MaintenancePlan> builder)
    {
        builder.ToTable("maintenance_plans", t =>
        {
            t.HasCheckConstraint("ck_maintenance_plans_one_target", "(asset_id IS NULL) <> (category_id IS NULL)");
            t.HasCheckConstraint("ck_maintenance_plans_interval_unit_range", "interval_unit BETWEEN 0 AND 3");
            t.HasCheckConstraint("ck_maintenance_plans_interval_positive", "interval_value > 0");
            t.HasCheckConstraint("ck_maintenance_plans_lead_days_non_negative", "lead_days >= 0");
            t.HasCheckConstraint("ck_maintenance_plans_priority_range", "priority BETWEEN 0 AND 3");
        });

        builder.HasKey(p => p.Id).HasName("pk_maintenance_plans");

        builder.Property(p => p.Id).HasColumnName("id");
        builder.Property(p => p.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
        builder.Property(p => p.Instructions).HasColumnName("instructions").HasMaxLength(4000);
        builder.Property(p => p.SiteId).HasColumnName("site_id");
        builder.Property(p => p.AssetId).HasColumnName("asset_id");
        builder.Property(p => p.CategoryId).HasColumnName("category_id");
        builder.Property(p => p.IntervalUnit).HasColumnName("interval_unit").HasConversion<short>();
        builder.Property(p => p.IntervalValue).HasColumnName("interval_value");
        builder.Property(p => p.NextDueOn).HasColumnName("next_due_on");
        builder.Property(p => p.LeadDays).HasColumnName("lead_days");
        builder.Property(p => p.Priority).HasColumnName("priority").HasConversion<short>();
        builder.Property(p => p.EstimatedMinutes).HasColumnName("estimated_minutes");
        builder.Property(p => p.IsActive).HasColumnName("is_active");
        builder.Property(p => p.LastGeneratedAtUtc).HasColumnName("last_generated_at_utc");
        builder.Property(p => p.CreatedAtUtc).HasColumnName("created_at_utc");
        builder.Property(p => p.UpdatedAtUtc).HasColumnName("updated_at_utc");

        builder.HasOne(p => p.Site).WithMany().HasForeignKey(p => p.SiteId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_maintenance_plans_site");

        builder.HasOne(p => p.Asset).WithMany().HasForeignKey(p => p.AssetId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_maintenance_plans_asset");

        builder.HasOne(p => p.Category).WithMany().HasForeignKey(p => p.CategoryId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_maintenance_plans_category");

        builder.HasIndex(p => new { p.IsActive, p.NextDueOn }).HasDatabaseName("ix_maintenance_plans_is_active_next_due_on");
        builder.HasIndex(p => p.SiteId).HasDatabaseName("ix_maintenance_plans_site_id");
        builder.HasIndex(p => p.AssetId).HasDatabaseName("ix_maintenance_plans_asset_id");
        builder.HasIndex(p => p.CategoryId).HasDatabaseName("ix_maintenance_plans_category_id");
    }
}

public sealed class MaintenanceTaskConfiguration : IEntityTypeConfiguration<MaintenanceTask>
{
    public void Configure(EntityTypeBuilder<MaintenanceTask> builder)
    {
        builder.ToTable("maintenance_tasks");
        builder.HasKey(t => t.Id).HasName("pk_maintenance_tasks");

        builder.Property(t => t.Id).HasColumnName("id");
        builder.Property(t => t.MaintenancePlanId).HasColumnName("maintenance_plan_id");
        builder.Property(t => t.Sequence).HasColumnName("sequence");
        builder.Property(t => t.Description).HasColumnName("description").HasMaxLength(500).IsRequired();

        builder.HasOne(t => t.MaintenancePlan).WithMany(p => p.Tasks).HasForeignKey(t => t.MaintenancePlanId)
            .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_maintenance_tasks_plan");

        builder.HasIndex(t => new { t.MaintenancePlanId, t.Sequence }).HasDatabaseName("ix_maintenance_tasks_plan_id_sequence");
    }
}
