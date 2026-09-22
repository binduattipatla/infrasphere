using InfraSphere.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InfraSphere.Infrastructure.Persistence.Configurations;

// Helpdesk: tickets, their categories and SLA policies, and the comment thread.

public sealed class ServiceRequestConfiguration : IEntityTypeConfiguration<ServiceRequest>
{
    public void Configure(EntityTypeBuilder<ServiceRequest> builder)
    {
        builder.ToTable("service_requests", t =>
        {
            t.HasCheckConstraint("ck_service_requests_status_range", "status BETWEEN 0 AND 7");
            t.HasCheckConstraint("ck_service_requests_priority_range", "priority BETWEEN 0 AND 3");
            t.HasCheckConstraint("ck_service_requests_paused_minutes_non_negative", "paused_minutes >= 0");
            t.HasCheckConstraint("ck_service_requests_rating_range", "satisfaction_rating IS NULL OR satisfaction_rating BETWEEN 1 AND 5");
            t.HasCheckConstraint("ck_service_requests_resolved_has_date", "status NOT IN (5, 6) OR resolved_at_utc IS NOT NULL");
            // Paused exactly when waiting on the requester or on parts.
            t.HasCheckConstraint("ck_service_requests_paused_when_waiting", "(status IN (3, 4)) = (paused_since_utc IS NOT NULL)");
        });

        builder.HasKey(r => r.Id).HasName("pk_service_requests");

        builder.Property(r => r.Id).HasColumnName("id");
        builder.Property(r => r.Number).HasColumnName("number").UseIdentityAlwaysColumn();
        builder.Property(r => r.Title).HasColumnName("title").HasMaxLength(200).IsRequired();
        builder.Property(r => r.Description).HasColumnName("description").HasMaxLength(4000);
        builder.Property(r => r.SiteId).HasColumnName("site_id");
        builder.Property(r => r.LocationId).HasColumnName("location_id");
        builder.Property(r => r.AssetId).HasColumnName("asset_id");
        builder.Property(r => r.CategoryId).HasColumnName("category_id");
        builder.Property(r => r.Priority).HasColumnName("priority").HasConversion<short>();
        builder.Property(r => r.Status).HasColumnName("status").HasConversion<short>();
        builder.Property(r => r.RequesterUserId).HasColumnName("requester_user_id");
        builder.Property(r => r.RequesterEmail).HasColumnName("requester_email").HasMaxLength(256);
        builder.Property(r => r.AssignedToUserId).HasColumnName("assigned_to_user_id");
        builder.Property(r => r.ResponseTargetMinutes).HasColumnName("response_target_minutes");
        builder.Property(r => r.ResolutionTargetMinutes).HasColumnName("resolution_target_minutes");
        builder.Property(r => r.ResponseDueAtUtc).HasColumnName("response_due_at_utc");
        builder.Property(r => r.ResolutionDueAtUtc).HasColumnName("resolution_due_at_utc");
        builder.Property(r => r.FirstRespondedAtUtc).HasColumnName("first_responded_at_utc");
        builder.Property(r => r.ResolvedAtUtc).HasColumnName("resolved_at_utc");
        builder.Property(r => r.ResolutionNotes).HasColumnName("resolution_notes").HasMaxLength(4000);
        builder.Property(r => r.ClosedAtUtc).HasColumnName("closed_at_utc");
        builder.Property(r => r.CancelledAtUtc).HasColumnName("cancelled_at_utc");
        builder.Property(r => r.PausedMinutes).HasColumnName("paused_minutes");
        builder.Property(r => r.PausedSinceUtc).HasColumnName("paused_since_utc");
        builder.Property(r => r.WorkOrderId).HasColumnName("work_order_id");
        builder.Property(r => r.SatisfactionRating).HasColumnName("satisfaction_rating");
        builder.Property(r => r.SatisfactionComment).HasColumnName("satisfaction_comment").HasMaxLength(2000);
        builder.Property(r => r.CreatedAtUtc).HasColumnName("created_at_utc");
        builder.Property(r => r.UpdatedAtUtc).HasColumnName("updated_at_utc");
        builder.Property(r => r.Version).IsRowVersion();

        builder.Ignore(r => r.Reference);
        builder.Ignore(r => r.IsTerminal);
        builder.Ignore(r => r.IsPaused);
        builder.Ignore(r => r.IsFinished);

        builder.HasOne(r => r.Site).WithMany().HasForeignKey(r => r.SiteId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_service_requests_site");

        builder.HasOne(r => r.Location).WithMany()
            .HasForeignKey(r => new { r.LocationId, r.SiteId })
            .HasPrincipalKey(l => new { l.Id, l.SiteId })
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_service_requests_location_same_site");

        builder.HasOne(r => r.Asset).WithMany().HasForeignKey(r => r.AssetId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_service_requests_asset");

        builder.HasOne(r => r.Category).WithMany().HasForeignKey(r => r.CategoryId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_service_requests_category");

        builder.HasOne(r => r.RequesterUser).WithMany().HasForeignKey(r => r.RequesterUserId)
            .OnDelete(DeleteBehavior.SetNull).HasConstraintName("fk_service_requests_requester");

        builder.HasOne(r => r.AssignedToUser).WithMany().HasForeignKey(r => r.AssignedToUserId)
            .OnDelete(DeleteBehavior.SetNull).HasConstraintName("fk_service_requests_assigned_to");

        builder.HasOne<WorkOrder>().WithMany().HasForeignKey(r => r.WorkOrderId)
            .OnDelete(DeleteBehavior.SetNull).HasConstraintName("fk_service_requests_work_order");

        builder.HasIndex(r => r.Number).IsUnique().HasDatabaseName("ix_service_requests_number");
        builder.HasIndex(r => new { r.SiteId, r.Status }).HasDatabaseName("ix_service_requests_site_id_status");
        // "My requests" — the requester's whole view of the module.
        builder.HasIndex(r => new { r.RequesterUserId, r.CreatedAtUtc }).HasDatabaseName("ix_service_requests_requester_created");
        builder.HasIndex(r => new { r.AssignedToUserId, r.Status }).HasDatabaseName("ix_service_requests_assigned_to_status");
        builder.HasIndex(r => r.CategoryId).HasDatabaseName("ix_service_requests_category_id");
        builder.HasIndex(r => r.AssetId).HasDatabaseName("ix_service_requests_asset_id");
        builder.HasIndex(r => new { r.LocationId, r.SiteId }).HasDatabaseName("ix_service_requests_location_id");
        builder.HasIndex(r => r.WorkOrderId).HasDatabaseName("ix_service_requests_work_order_id");
        // "What is about to breach" — the agent's most-asked question.
        builder.HasIndex(r => new { r.Status, r.ResolutionDueAtUtc }).HasDatabaseName("ix_service_requests_status_resolution_due");
    }
}

public sealed class RequestCategoryConfiguration : IEntityTypeConfiguration<RequestCategory>
{
    public void Configure(EntityTypeBuilder<RequestCategory> builder)
    {
        builder.ToTable("request_categories", t => t.HasCheckConstraint("ck_request_categories_default_priority_range", "default_priority BETWEEN 0 AND 3"));
        builder.HasKey(c => c.Id).HasName("pk_request_categories");

        builder.Property(c => c.Id).HasColumnName("id");
        builder.Property(c => c.Code).HasColumnName("code").HasMaxLength(32).IsRequired();
        builder.Property(c => c.Name).HasColumnName("name").HasMaxLength(150).IsRequired();
        builder.Property(c => c.Description).HasColumnName("description").HasMaxLength(400);
        builder.Property(c => c.DefaultPriority).HasColumnName("default_priority").HasConversion<short>();
        builder.Property(c => c.IsActive).HasColumnName("is_active");
        builder.Property(c => c.CreatedAtUtc).HasColumnName("created_at_utc");
        builder.Property(c => c.UpdatedAtUtc).HasColumnName("updated_at_utc");

        builder.HasIndex(c => c.Code).IsUnique().HasDatabaseName("ix_request_categories_code");
    }
}

public sealed class SlaPolicyConfiguration : IEntityTypeConfiguration<SlaPolicy>
{
    public void Configure(EntityTypeBuilder<SlaPolicy> builder)
    {
        builder.ToTable("sla_policies", t =>
        {
            t.HasCheckConstraint("ck_sla_policies_priority_range", "priority BETWEEN 0 AND 3");
            t.HasCheckConstraint("ck_sla_policies_response_positive", "response_minutes > 0");
            t.HasCheckConstraint("ck_sla_policies_resolution_after_response", "resolution_minutes >= response_minutes");
        });

        builder.HasKey(p => p.Id).HasName("pk_sla_policies");

        builder.Property(p => p.Id).HasColumnName("id");
        builder.Property(p => p.CategoryId).HasColumnName("category_id");
        builder.Property(p => p.Priority).HasColumnName("priority").HasConversion<short>();
        builder.Property(p => p.ResponseMinutes).HasColumnName("response_minutes");
        builder.Property(p => p.ResolutionMinutes).HasColumnName("resolution_minutes");
        builder.Property(p => p.CreatedAtUtc).HasColumnName("created_at_utc");
        builder.Property(p => p.UpdatedAtUtc).HasColumnName("updated_at_utc");

        builder.HasOne(p => p.Category).WithMany().HasForeignKey(p => p.CategoryId)
            .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_sla_policies_category");

        // One policy per category and priority; the estate-wide default (no category) is
        // unique per priority by its own partial index, since NULLs are distinct.
        builder.HasIndex(p => new { p.CategoryId, p.Priority }).IsUnique().HasFilter("category_id IS NOT NULL")
            .HasDatabaseName("ix_sla_policies_category_id_priority");
        builder.HasIndex(p => p.Priority).IsUnique().HasFilter("category_id IS NULL")
            .HasDatabaseName("ix_sla_policies_default_priority");
    }
}

public sealed class RequestCommentConfiguration : IEntityTypeConfiguration<RequestComment>
{
    public void Configure(EntityTypeBuilder<RequestComment> builder)
    {
        builder.ToTable("request_comments");
        builder.HasKey(c => c.Id).HasName("pk_request_comments");

        builder.Property(c => c.Id).HasColumnName("id");
        builder.Property(c => c.ServiceRequestId).HasColumnName("service_request_id");
        builder.Property(c => c.AuthorUserId).HasColumnName("author_user_id");
        builder.Property(c => c.ActorEmail).HasColumnName("actor_email").HasMaxLength(256);
        builder.Property(c => c.Body).HasColumnName("body").HasMaxLength(4000).IsRequired();
        builder.Property(c => c.IsInternal).HasColumnName("is_internal");
        builder.Property(c => c.CreatedAtUtc).HasColumnName("created_at_utc");

        builder.HasOne(c => c.ServiceRequest).WithMany(r => r.Comments).HasForeignKey(c => c.ServiceRequestId)
            .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_request_comments_service_request");

        builder.HasOne(c => c.AuthorUser).WithMany().HasForeignKey(c => c.AuthorUserId)
            .OnDelete(DeleteBehavior.SetNull).HasConstraintName("fk_request_comments_author");

        builder.HasIndex(c => new { c.ServiceRequestId, c.CreatedAtUtc }).HasDatabaseName("ix_request_comments_request_id_created_at_utc");
        builder.HasIndex(c => c.AuthorUserId).HasDatabaseName("ix_request_comments_author_user_id");
    }
}
