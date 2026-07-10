using InfraSphere.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InfraSphere.Infrastructure.Persistence.Configurations;

public sealed class SiteConfiguration : IEntityTypeConfiguration<Site>
{
    public void Configure(EntityTypeBuilder<Site> builder)
    {
        builder.ToTable("sites", t => t.HasCheckConstraint(
            "ck_sites_gross_area_non_negative",
            "gross_area_sqft IS NULL OR gross_area_sqft >= 0"));

        builder.HasKey(s => s.Id).HasName("pk_sites");

        builder.Property(s => s.Id).HasColumnName("id");
        builder.Property(s => s.Code).HasColumnName("code").HasMaxLength(32).IsRequired();
        builder.Property(s => s.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
        builder.Property(s => s.AddressLine1).HasColumnName("address_line1").HasMaxLength(200);
        builder.Property(s => s.AddressLine2).HasColumnName("address_line2").HasMaxLength(200);
        builder.Property(s => s.City).HasColumnName("city").HasMaxLength(100);
        builder.Property(s => s.State).HasColumnName("state").HasMaxLength(100);
        builder.Property(s => s.PostalCode).HasColumnName("postal_code").HasMaxLength(20);
        builder.Property(s => s.Country).HasColumnName("country").HasMaxLength(100);
        builder.Property(s => s.TimezoneId).HasColumnName("timezone_id").HasMaxLength(64).IsRequired().HasDefaultValue("UTC");
        builder.Property(s => s.GrossAreaSqFt).HasColumnName("gross_area_sqft").HasPrecision(18, 2);
        // The sentinel matters: without it EF treats false (the CLR default) as "not set"
        // and lets the database default win, so an inactive site would be saved as active.
        builder.Property(s => s.IsActive).HasColumnName("is_active").HasDefaultValue(true).HasSentinel(true);
        builder.Property(s => s.CreatedAtUtc).HasColumnName("created_at_utc");
        builder.Property(s => s.UpdatedAtUtc).HasColumnName("updated_at_utc");

        builder.HasIndex(s => s.Code).IsUnique().HasDatabaseName("ix_sites_code");
        builder.HasIndex(s => s.IsActive).HasDatabaseName("ix_sites_is_active");
    }
}

public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users", t =>
        {
            t.HasCheckConstraint("ck_users_access_failed_count_non_negative", "access_failed_count >= 0");
            t.HasCheckConstraint("ck_users_status_range", "status BETWEEN 0 AND 3");
        });

        builder.HasKey(u => u.Id).HasName("pk_users");

        builder.Property(u => u.Id).HasColumnName("id");
        builder.Property(u => u.Email).HasColumnName("email").HasMaxLength(256).IsRequired();
        builder.Property(u => u.NormalizedEmail).HasColumnName("normalized_email").HasMaxLength(256).IsRequired();
        builder.Property(u => u.EmailConfirmed).HasColumnName("email_confirmed").HasDefaultValue(false);
        builder.Property(u => u.PasswordHash).HasColumnName("password_hash").HasMaxLength(512).IsRequired();
        builder.Property(u => u.SecurityStamp).HasColumnName("security_stamp");
        builder.Property(u => u.FirstName).HasColumnName("first_name").HasMaxLength(100).IsRequired();
        builder.Property(u => u.LastName).HasColumnName("last_name").HasMaxLength(100).IsRequired();
        builder.Property(u => u.PhoneNumber).HasColumnName("phone_number").HasMaxLength(32);
        builder.Property(u => u.JobTitle).HasColumnName("job_title").HasMaxLength(150);
        builder.Property(u => u.EmployeeNumber).HasColumnName("employee_number").HasMaxLength(64);
        builder.Property(u => u.PrimarySiteId).HasColumnName("primary_site_id");

        // Persisted as smallint. The enum's numeric values are part of the database
        // contract, so they must never be renumbered.
        builder.Property(u => u.Status)
            .HasColumnName("status")
            .HasConversion<short>()
            .HasDefaultValue(Domain.Enums.UserStatus.Active)
            // PendingActivation is 0, the CLR default. Without a sentinel EF would omit it
            // from the INSERT and the database default would silently activate the account.
            .HasSentinel(Domain.Enums.UserStatus.Active);

        builder.Property(u => u.AccessFailedCount).HasColumnName("access_failed_count").HasDefaultValue(0);
        builder.Property(u => u.LockoutEndUtc).HasColumnName("lockout_end_utc");
        builder.Property(u => u.LastLoginAtUtc).HasColumnName("last_login_at_utc");
        builder.Property(u => u.PasswordChangedAtUtc).HasColumnName("password_changed_at_utc");
        builder.Property(u => u.CreatedAtUtc).HasColumnName("created_at_utc");
        builder.Property(u => u.UpdatedAtUtc).HasColumnName("updated_at_utc");

        // FullName is computed from the two name columns; there is nothing to store.
        builder.Ignore(u => u.FullName);

        builder.HasIndex(u => u.NormalizedEmail).IsUnique().HasDatabaseName("ix_users_normalized_email");
        builder.HasIndex(u => u.PrimarySiteId).HasDatabaseName("ix_users_primary_site_id");
        builder.HasIndex(u => u.Status).HasDatabaseName("ix_users_status");

        // Partial unique index: employee numbers are unique when present, but many users
        // (external vendor contacts, service accounts) legitimately have none. A plain
        // unique index would allow only one such row.
        builder.HasIndex(u => u.EmployeeNumber)
            .IsUnique()
            .HasFilter("employee_number IS NOT NULL")
            .HasDatabaseName("ix_users_employee_number");

        builder.HasOne(u => u.PrimarySite)
            .WithMany(s => s.PrimaryUsers)
            .HasForeignKey(u => u.PrimarySiteId)
            // Retiring a site must not delete the people who worked there.
            .OnDelete(DeleteBehavior.SetNull)
            .HasConstraintName("fk_users_primary_site");
    }
}

public sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.ToTable("roles");
        builder.HasKey(r => r.Id).HasName("pk_roles");

        builder.Property(r => r.Id).HasColumnName("id");
        builder.Property(r => r.Name).HasColumnName("name").HasMaxLength(100).IsRequired();
        builder.Property(r => r.NormalizedName).HasColumnName("normalized_name").HasMaxLength(100).IsRequired();
        builder.Property(r => r.Description).HasColumnName("description").HasMaxLength(400);
        builder.Property(r => r.IsSystemRole).HasColumnName("is_system_role").HasDefaultValue(false);
        builder.Property(r => r.CreatedAtUtc).HasColumnName("created_at_utc");
        builder.Property(r => r.UpdatedAtUtc).HasColumnName("updated_at_utc");

        builder.HasIndex(r => r.NormalizedName).IsUnique().HasDatabaseName("ix_roles_normalized_name");
    }
}

public sealed class PermissionConfiguration : IEntityTypeConfiguration<Permission>
{
    public void Configure(EntityTypeBuilder<Permission> builder)
    {
        builder.ToTable("permissions");
        builder.HasKey(p => p.Id).HasName("pk_permissions");

        builder.Property(p => p.Id).HasColumnName("id");
        builder.Property(p => p.Name).HasColumnName("name").HasMaxLength(150).IsRequired();
        builder.Property(p => p.Module).HasColumnName("module").HasMaxLength(60).IsRequired();
        builder.Property(p => p.Description).HasColumnName("description").HasMaxLength(400);
        builder.Property(p => p.CreatedAtUtc).HasColumnName("created_at_utc");

        builder.HasIndex(p => p.Name).IsUnique().HasDatabaseName("ix_permissions_name");
        builder.HasIndex(p => p.Module).HasDatabaseName("ix_permissions_module");
    }
}

public sealed class UserRoleConfiguration : IEntityTypeConfiguration<UserRole>
{
    public void Configure(EntityTypeBuilder<UserRole> builder)
    {
        builder.ToTable("user_roles");
        builder.HasKey(ur => new { ur.UserId, ur.RoleId }).HasName("pk_user_roles");

        builder.Property(ur => ur.UserId).HasColumnName("user_id");
        builder.Property(ur => ur.RoleId).HasColumnName("role_id");
        builder.Property(ur => ur.AssignedAtUtc).HasColumnName("assigned_at_utc");
        builder.Property(ur => ur.AssignedByUserId).HasColumnName("assigned_by_user_id");

        builder.HasOne(ur => ur.User)
            .WithMany(u => u.UserRoles)
            .HasForeignKey(ur => ur.UserId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("fk_user_roles_user");

        builder.HasOne(ur => ur.Role)
            .WithMany(r => r.UserRoles)
            .HasForeignKey(ur => ur.RoleId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("fk_user_roles_role");

        // Deleting the administrator who made an assignment must not delete the
        // assignment, so this leg is SetNull and, crucially, NoAction-free: it is a
        // second FK back to users and would otherwise create a multiple-cascade-path
        // error on SQL-family providers.
        builder.HasOne(ur => ur.AssignedByUser)
            .WithMany()
            .HasForeignKey(ur => ur.AssignedByUserId)
            .OnDelete(DeleteBehavior.SetNull)
            .HasConstraintName("fk_user_roles_assigned_by");

        builder.HasIndex(ur => ur.RoleId).HasDatabaseName("ix_user_roles_role_id");
    }
}

public sealed class RolePermissionConfiguration : IEntityTypeConfiguration<RolePermission>
{
    public void Configure(EntityTypeBuilder<RolePermission> builder)
    {
        builder.ToTable("role_permissions");
        builder.HasKey(rp => new { rp.RoleId, rp.PermissionId }).HasName("pk_role_permissions");

        builder.Property(rp => rp.RoleId).HasColumnName("role_id");
        builder.Property(rp => rp.PermissionId).HasColumnName("permission_id");
        builder.Property(rp => rp.GrantedAtUtc).HasColumnName("granted_at_utc");

        builder.HasOne(rp => rp.Role)
            .WithMany(r => r.RolePermissions)
            .HasForeignKey(rp => rp.RoleId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("fk_role_permissions_role");

        builder.HasOne(rp => rp.Permission)
            .WithMany(p => p.RolePermissions)
            .HasForeignKey(rp => rp.PermissionId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("fk_role_permissions_permission");

        builder.HasIndex(rp => rp.PermissionId).HasDatabaseName("ix_role_permissions_permission_id");
    }
}

public sealed class UserSiteConfiguration : IEntityTypeConfiguration<UserSite>
{
    public void Configure(EntityTypeBuilder<UserSite> builder)
    {
        builder.ToTable("user_sites");
        builder.HasKey(us => new { us.UserId, us.SiteId }).HasName("pk_user_sites");

        builder.Property(us => us.UserId).HasColumnName("user_id");
        builder.Property(us => us.SiteId).HasColumnName("site_id");
        builder.Property(us => us.AssignedAtUtc).HasColumnName("assigned_at_utc");

        builder.HasOne(us => us.User)
            .WithMany(u => u.UserSites)
            .HasForeignKey(us => us.UserId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("fk_user_sites_user");

        builder.HasOne(us => us.Site)
            .WithMany(s => s.UserSites)
            .HasForeignKey(us => us.SiteId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("fk_user_sites_site");

        builder.HasIndex(us => us.SiteId).HasDatabaseName("ix_user_sites_site_id");
    }
}
