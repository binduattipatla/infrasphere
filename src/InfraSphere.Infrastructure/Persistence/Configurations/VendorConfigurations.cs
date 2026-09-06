using InfraSphere.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InfraSphere.Infrastructure.Persistence.Configurations;

// Vendors: contractors, their people, contracts with SLAs, and evaluations. Vendors are
// deactivated, never deleted — work orders and evaluations go on referring to them.

public sealed class VendorConfiguration : IEntityTypeConfiguration<Vendor>
{
    public void Configure(EntityTypeBuilder<Vendor> builder)
    {
        builder.ToTable("vendors", t => t.HasCheckConstraint("ck_vendors_status_range", "status BETWEEN 0 AND 3"));
        builder.HasKey(v => v.Id).HasName("pk_vendors");

        builder.Property(v => v.Id).HasColumnName("id");
        builder.Property(v => v.Code).HasColumnName("code").HasMaxLength(32).IsRequired();
        builder.Property(v => v.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
        builder.Property(v => v.Trade).HasColumnName("trade").HasMaxLength(100);
        builder.Property(v => v.Status).HasColumnName("status").HasConversion<short>();
        builder.Property(v => v.Email).HasColumnName("email").HasMaxLength(256);
        builder.Property(v => v.Phone).HasColumnName("phone").HasMaxLength(32);
        builder.Property(v => v.Website).HasColumnName("website").HasMaxLength(256);
        builder.Property(v => v.AddressLine1).HasColumnName("address_line1").HasMaxLength(200);
        builder.Property(v => v.City).HasColumnName("city").HasMaxLength(100);
        builder.Property(v => v.Country).HasColumnName("country").HasMaxLength(100);
        builder.Property(v => v.TaxNumber).HasColumnName("tax_number").HasMaxLength(64);
        builder.Property(v => v.InsuranceProvider).HasColumnName("insurance_provider").HasMaxLength(200);
        builder.Property(v => v.InsurancePolicyNumber).HasColumnName("insurance_policy_number").HasMaxLength(100);
        builder.Property(v => v.InsuranceExpiresOn).HasColumnName("insurance_expires_on");
        builder.Property(v => v.Notes).HasColumnName("notes").HasMaxLength(4000);
        builder.Property(v => v.CreatedAtUtc).HasColumnName("created_at_utc");
        builder.Property(v => v.UpdatedAtUtc).HasColumnName("updated_at_utc");

        builder.HasIndex(v => v.Code).IsUnique().HasDatabaseName("ix_vendors_code");
        builder.HasIndex(v => v.Status).HasDatabaseName("ix_vendors_status");
        // "Whose insurance lapses in the next 30 days" is a compliance question asked often.
        builder.HasIndex(v => v.InsuranceExpiresOn).HasFilter("insurance_expires_on IS NOT NULL").HasDatabaseName("ix_vendors_insurance_expires_on");
    }
}

public sealed class VendorContactConfiguration : IEntityTypeConfiguration<VendorContact>
{
    public void Configure(EntityTypeBuilder<VendorContact> builder)
    {
        builder.ToTable("vendor_contacts");
        builder.HasKey(c => c.Id).HasName("pk_vendor_contacts");

        builder.Property(c => c.Id).HasColumnName("id");
        builder.Property(c => c.VendorId).HasColumnName("vendor_id");
        builder.Property(c => c.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
        builder.Property(c => c.Email).HasColumnName("email").HasMaxLength(256);
        builder.Property(c => c.Phone).HasColumnName("phone").HasMaxLength(32);
        builder.Property(c => c.JobTitle).HasColumnName("job_title").HasMaxLength(150);
        builder.Property(c => c.IsPrimary).HasColumnName("is_primary");
        builder.Property(c => c.UserId).HasColumnName("user_id");
        builder.Property(c => c.CreatedAtUtc).HasColumnName("created_at_utc");
        builder.Property(c => c.UpdatedAtUtc).HasColumnName("updated_at_utc");

        builder.HasOne(c => c.Vendor).WithMany(v => v.Contacts).HasForeignKey(c => c.VendorId)
            .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_vendor_contacts_vendor");

        builder.HasOne(c => c.User).WithMany().HasForeignKey(c => c.UserId)
            .OnDelete(DeleteBehavior.SetNull).HasConstraintName("fk_vendor_contacts_user");

        builder.HasIndex(c => c.VendorId).HasDatabaseName("ix_vendor_contacts_vendor_id");
        // One account, one vendor: otherwise "which company's work can this person see"
        // has two answers.
        builder.HasIndex(c => c.UserId).IsUnique().HasFilter("user_id IS NOT NULL").HasDatabaseName("ix_vendor_contacts_user_id");
    }
}

public sealed class ContractConfiguration : IEntityTypeConfiguration<Contract>
{
    public void Configure(EntityTypeBuilder<Contract> builder)
    {
        builder.ToTable("contracts", t =>
        {
            t.HasCheckConstraint("ck_contracts_dates_ordered", "ends_on >= starts_on");
            t.HasCheckConstraint("ck_contracts_value_non_negative", "value IS NULL OR value >= 0");
            t.HasCheckConstraint("ck_contracts_value_has_currency", "value IS NULL OR currency_code IS NOT NULL");
            t.HasCheckConstraint("ck_contracts_renewal_notice_non_negative", "renewal_notice_days >= 0");
        });

        builder.HasKey(c => c.Id).HasName("pk_contracts");

        builder.Property(c => c.Id).HasColumnName("id");
        builder.Property(c => c.VendorId).HasColumnName("vendor_id");
        builder.Property(c => c.Reference).HasColumnName("reference").HasMaxLength(64).IsRequired();
        builder.Property(c => c.Title).HasColumnName("title").HasMaxLength(200).IsRequired();
        builder.Property(c => c.Scope).HasColumnName("scope").HasMaxLength(4000);
        builder.Property(c => c.SiteId).HasColumnName("site_id");
        builder.Property(c => c.StartsOn).HasColumnName("starts_on");
        builder.Property(c => c.EndsOn).HasColumnName("ends_on");
        builder.Property(c => c.RenewalNoticeDays).HasColumnName("renewal_notice_days");
        builder.Property(c => c.Value).HasColumnName("value").HasPrecision(18, 2);
        builder.Property(c => c.CurrencyCode).HasColumnName("currency_code").HasMaxLength(3).IsFixedLength();
        builder.Property(c => c.TerminatedAtUtc).HasColumnName("terminated_at_utc");
        builder.Property(c => c.TerminationReason).HasColumnName("termination_reason").HasMaxLength(400);
        builder.Property(c => c.CreatedAtUtc).HasColumnName("created_at_utc");
        builder.Property(c => c.UpdatedAtUtc).HasColumnName("updated_at_utc");

        builder.HasOne(c => c.Vendor).WithMany(v => v.Contracts).HasForeignKey(c => c.VendorId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_contracts_vendor");

        builder.HasOne(c => c.Site).WithMany().HasForeignKey(c => c.SiteId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_contracts_site");

        builder.HasIndex(c => c.Reference).IsUnique().HasDatabaseName("ix_contracts_reference");
        builder.HasIndex(c => new { c.VendorId, c.EndsOn }).HasDatabaseName("ix_contracts_vendor_id_ends_on");
        builder.HasIndex(c => c.SiteId).HasDatabaseName("ix_contracts_site_id");
    }
}

public sealed class ServiceLevelAgreementConfiguration : IEntityTypeConfiguration<ServiceLevelAgreement>
{
    public void Configure(EntityTypeBuilder<ServiceLevelAgreement> builder)
    {
        builder.ToTable("service_level_agreements", t =>
        {
            t.HasCheckConstraint("ck_service_level_agreements_priority_range", "priority BETWEEN 0 AND 3");
            t.HasCheckConstraint("ck_service_level_agreements_response_positive", "response_minutes > 0");
            t.HasCheckConstraint("ck_service_level_agreements_resolution_after_response", "resolution_minutes >= response_minutes");
        });

        builder.HasKey(s => s.Id).HasName("pk_service_level_agreements");

        builder.Property(s => s.Id).HasColumnName("id");
        builder.Property(s => s.ContractId).HasColumnName("contract_id");
        builder.Property(s => s.Priority).HasColumnName("priority").HasConversion<short>();
        builder.Property(s => s.ResponseMinutes).HasColumnName("response_minutes");
        builder.Property(s => s.ResolutionMinutes).HasColumnName("resolution_minutes");

        builder.HasOne(s => s.Contract).WithMany(c => c.ServiceLevels).HasForeignKey(s => s.ContractId)
            .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_service_level_agreements_contract");

        builder.HasIndex(s => new { s.ContractId, s.Priority }).IsUnique().HasDatabaseName("ix_service_level_agreements_contract_id_priority");
    }
}

public sealed class VendorEvaluationConfiguration : IEntityTypeConfiguration<VendorEvaluation>
{
    public void Configure(EntityTypeBuilder<VendorEvaluation> builder)
    {
        builder.ToTable("vendor_evaluations", t =>
        {
            t.HasCheckConstraint("ck_vendor_evaluations_period_ordered", "period_end >= period_start");
            foreach (var column in new[] { "quality_score", "timeliness_score", "cost_score", "safety_score" })
            {
                t.HasCheckConstraint($"ck_vendor_evaluations_{column}_range", $"{column} BETWEEN 1 AND 5");
            }
            t.HasCheckConstraint("ck_vendor_evaluations_on_time_within_completed", "work_orders_on_time <= work_orders_completed");
        });

        builder.HasKey(e => e.Id).HasName("pk_vendor_evaluations");

        builder.Property(e => e.Id).HasColumnName("id");
        builder.Property(e => e.VendorId).HasColumnName("vendor_id");
        builder.Property(e => e.PeriodStart).HasColumnName("period_start");
        builder.Property(e => e.PeriodEnd).HasColumnName("period_end");
        builder.Property(e => e.QualityScore).HasColumnName("quality_score");
        builder.Property(e => e.TimelinessScore).HasColumnName("timeliness_score");
        builder.Property(e => e.CostScore).HasColumnName("cost_score");
        builder.Property(e => e.SafetyScore).HasColumnName("safety_score");
        builder.Property(e => e.Comments).HasColumnName("comments").HasMaxLength(4000);
        builder.Property(e => e.WorkOrdersCompleted).HasColumnName("work_orders_completed");
        builder.Property(e => e.WorkOrdersOnTime).HasColumnName("work_orders_on_time");
        builder.Property(e => e.EvaluatedByUserId).HasColumnName("evaluated_by_user_id");
        builder.Property(e => e.ActorEmail).HasColumnName("actor_email").HasMaxLength(256);
        builder.Property(e => e.EvaluatedAtUtc).HasColumnName("evaluated_at_utc");

        builder.Ignore(e => e.OverallScore);

        builder.HasOne(e => e.Vendor).WithMany(v => v.Evaluations).HasForeignKey(e => e.VendorId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_vendor_evaluations_vendor");

        builder.HasOne(e => e.EvaluatedByUser).WithMany().HasForeignKey(e => e.EvaluatedByUserId)
            .OnDelete(DeleteBehavior.SetNull).HasConstraintName("fk_vendor_evaluations_evaluated_by");

        builder.HasIndex(e => new { e.VendorId, e.PeriodEnd }).HasDatabaseName("ix_vendor_evaluations_vendor_id_period_end");
        builder.HasIndex(e => e.EvaluatedByUserId).HasDatabaseName("ix_vendor_evaluations_evaluated_by_user_id");
    }
}
