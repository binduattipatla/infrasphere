using InfraSphere.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InfraSphere.Infrastructure.Persistence.Configurations;

public sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("refresh_tokens");
        builder.HasKey(t => t.Id).HasName("pk_refresh_tokens");

        builder.Property(t => t.Id).HasColumnName("id");
        builder.Property(t => t.UserId).HasColumnName("user_id");
        builder.Property(t => t.TokenHash).HasColumnName("token_hash").HasMaxLength(128).IsRequired();
        builder.Property(t => t.ExpiresAtUtc).HasColumnName("expires_at_utc");
        builder.Property(t => t.CreatedAtUtc).HasColumnName("created_at_utc");
        builder.Property(t => t.CreatedByIp).HasColumnName("created_by_ip").HasMaxLength(64);
        builder.Property(t => t.RevokedAtUtc).HasColumnName("revoked_at_utc");
        builder.Property(t => t.RevokedByIp).HasColumnName("revoked_by_ip").HasMaxLength(64);
        builder.Property(t => t.RevocationReason).HasColumnName("revocation_reason").HasMaxLength(200);
        builder.Property(t => t.ReplacedByTokenHash).HasColumnName("replaced_by_token_hash").HasMaxLength(128);

        // Computed from the columns above; nothing to persist.
        builder.Ignore(t => t.IsRevoked);

        builder.HasOne(t => t.User)
            .WithMany(u => u.RefreshTokens)
            .HasForeignKey(t => t.UserId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("fk_refresh_tokens_user");

        // Unique: the hash is how a presented token is looked up, and two rows sharing one
        // would make the lookup ambiguous.
        builder.HasIndex(t => t.TokenHash).IsUnique().HasDatabaseName("ix_refresh_tokens_token_hash");
        builder.HasIndex(t => t.UserId).HasDatabaseName("ix_refresh_tokens_user_id");

        // Supports the housekeeping sweep that deletes long-expired tokens.
        builder.HasIndex(t => t.ExpiresAtUtc).HasDatabaseName("ix_refresh_tokens_expires_at_utc");
    }
}

public sealed class PasswordResetTokenConfiguration : IEntityTypeConfiguration<PasswordResetToken>
{
    public void Configure(EntityTypeBuilder<PasswordResetToken> builder)
    {
        builder.ToTable("password_reset_tokens");
        builder.HasKey(t => t.Id).HasName("pk_password_reset_tokens");

        builder.Property(t => t.Id).HasColumnName("id");
        builder.Property(t => t.UserId).HasColumnName("user_id");
        builder.Property(t => t.TokenHash).HasColumnName("token_hash").HasMaxLength(128).IsRequired();
        builder.Property(t => t.ExpiresAtUtc).HasColumnName("expires_at_utc");
        builder.Property(t => t.ConsumedAtUtc).HasColumnName("consumed_at_utc");
        builder.Property(t => t.CreatedAtUtc).HasColumnName("created_at_utc");
        builder.Property(t => t.RequestedByIp).HasColumnName("requested_by_ip").HasMaxLength(64);

        builder.HasOne(t => t.User)
            .WithMany(u => u.PasswordResetTokens)
            .HasForeignKey(t => t.UserId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("fk_password_reset_tokens_user");

        builder.HasIndex(t => t.TokenHash).IsUnique().HasDatabaseName("ix_password_reset_tokens_token_hash");
        builder.HasIndex(t => t.UserId).HasDatabaseName("ix_password_reset_tokens_user_id");
    }
}

public sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> builder)
    {
        builder.ToTable("audit_logs");
        builder.HasKey(a => a.Id).HasName("pk_audit_logs");

        builder.Property(a => a.Id).HasColumnName("id").ValueGeneratedOnAdd();
        builder.Property(a => a.OccurredAtUtc).HasColumnName("occurred_at_utc");
        builder.Property(a => a.UserId).HasColumnName("user_id");
        builder.Property(a => a.ActorEmail).HasColumnName("actor_email").HasMaxLength(256);
        builder.Property(a => a.EventType).HasColumnName("event_type").HasMaxLength(100).IsRequired();
        builder.Property(a => a.EntityType).HasColumnName("entity_type").HasMaxLength(100);
        builder.Property(a => a.EntityId).HasColumnName("entity_id").HasMaxLength(100);
        // Sentinel for the same reason as sites.is_active: a failed event must be stored as
        // failed, not replaced by the column default.
        builder.Property(a => a.Succeeded).HasColumnName("succeeded").HasDefaultValue(true).HasSentinel(true);
        builder.Property(a => a.IpAddress).HasColumnName("ip_address").HasMaxLength(64);
        builder.Property(a => a.UserAgent).HasColumnName("user_agent").HasMaxLength(400);

        // jsonb rather than text: the compliance module filters on keys inside the payload,
        // and jsonb can be indexed for that.
        builder.Property(a => a.Details).HasColumnName("details").HasColumnType("jsonb");

        builder.HasOne(a => a.User)
            .WithMany()
            .HasForeignKey(a => a.UserId)
            // The trail outlives the account. ActorEmail is denormalised so the entry
            // stays readable once this FK goes null.
            .OnDelete(DeleteBehavior.SetNull)
            .HasConstraintName("fk_audit_logs_user");

        builder.HasIndex(a => a.OccurredAtUtc).IsDescending().HasDatabaseName("ix_audit_logs_occurred_at_utc");
        builder.HasIndex(a => a.UserId).HasDatabaseName("ix_audit_logs_user_id");
        builder.HasIndex(a => a.EventType).HasDatabaseName("ix_audit_logs_event_type");
        builder.HasIndex(a => new { a.EntityType, a.EntityId }).HasDatabaseName("ix_audit_logs_entity");
    }
}
