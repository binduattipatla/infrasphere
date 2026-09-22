using InfraSphere.Application.Abstractions;
using InfraSphere.Domain.Common;
using InfraSphere.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace InfraSphere.Infrastructure.Persistence;

/// <summary>
/// The EF Core model for InfraSphere.
/// </summary>
/// <remarks>
/// Entity shape lives in the <c>IEntityTypeConfiguration</c> classes under
/// <c>Persistence/Configurations</c>, not in this file, so adding an entity does not mean
/// editing a method that every entity already shares.
/// <para>
/// Table and column names are snake_case throughout, spelled out explicitly in the
/// configurations. That is deliberate: an inferred naming convention is invisible when
/// reading a class, and the SQL a DBA sees should match what the code says it will be.
/// </para>
/// </remarks>
public class InfraSphereDbContext : DbContext
{
    private readonly IDateTimeProvider _clock;

    public InfraSphereDbContext(DbContextOptions<InfraSphereDbContext> options, IDateTimeProvider clock)
        : base(options)
    {
        _clock = clock;
    }

    public DbSet<Site> Sites => Set<Site>();

    public DbSet<User> Users => Set<User>();

    public DbSet<Role> Roles => Set<Role>();

    public DbSet<Permission> Permissions => Set<Permission>();

    public DbSet<UserRole> UserRoles => Set<UserRole>();

    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();

    public DbSet<UserSite> UserSites => Set<UserSite>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();

    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    public DbSet<AssetCategory> AssetCategories => Set<AssetCategory>();

    public DbSet<Location> Locations => Set<Location>();

    public DbSet<Asset> Assets => Set<Asset>();

    public DbSet<AssetLifecycleEvent> AssetLifecycleEvents => Set<AssetLifecycleEvent>();

    public DbSet<AssetDocument> AssetDocuments => Set<AssetDocument>();

    public DbSet<AssetMeter> AssetMeters => Set<AssetMeter>();

    public DbSet<MeterReading> MeterReadings => Set<MeterReading>();

    public DbSet<WorkOrder> WorkOrders => Set<WorkOrder>();

    public DbSet<WorkOrderTask> WorkOrderTasks => Set<WorkOrderTask>();

    public DbSet<WorkOrderLog> WorkOrderLogs => Set<WorkOrderLog>();

    public DbSet<WorkOrderApproval> WorkOrderApprovals => Set<WorkOrderApproval>();

    public DbSet<MaintenancePlan> MaintenancePlans => Set<MaintenancePlan>();

    public DbSet<MaintenanceTask> MaintenanceTasks => Set<MaintenanceTask>();

    public DbSet<Vendor> Vendors => Set<Vendor>();

    public DbSet<VendorContact> VendorContacts => Set<VendorContact>();

    public DbSet<Contract> Contracts => Set<Contract>();

    public DbSet<ServiceLevelAgreement> ServiceLevelAgreements => Set<ServiceLevelAgreement>();

    public DbSet<VendorEvaluation> VendorEvaluations => Set<VendorEvaluation>();

    public DbSet<ServiceRequest> ServiceRequests => Set<ServiceRequest>();

    public DbSet<RequestCategory> RequestCategories => Set<RequestCategory>();

    public DbSet<SlaPolicy> SlaPolicies => Set<SlaPolicy>();

    public DbSet<RequestComment> RequestComments => Set<RequestComment>();

    public DbSet<ComplianceObligation> ComplianceObligations => Set<ComplianceObligation>();

    public DbSet<ComplianceAttestation> ComplianceAttestations => Set<ComplianceAttestation>();

    public DbSet<Workspace> Workspaces => Set<Workspace>();

    public DbSet<SpaceAllocation> SpaceAllocations => Set<SpaceAllocation>();

    public DbSet<OccupancyReading> OccupancyReadings => Set<OccupancyReading>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(InfraSphereDbContext).Assembly);
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        ApplyAuditStamps();
        return base.SaveChangesAsync(cancellationToken);
    }

    public override int SaveChanges()
    {
        ApplyAuditStamps();
        return base.SaveChanges();
    }

    /// <summary>
    /// Stamps created and updated timestamps centrally.
    /// </summary>
    /// <remarks>
    /// Doing it here rather than at each call site means the stamps cannot be forgotten,
    /// and every row in one transaction gets the identical timestamp rather than times
    /// that differ by however long the method took.
    /// </remarks>
    private void ApplyAuditStamps()
    {
        var now = _clock.UtcNow;

        foreach (var entry in ChangeTracker.Entries<AuditableEntity>())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    entry.Entity.CreatedAtUtc = now;
                    break;

                case EntityState.Modified:
                    // Never let an update rewrite the creation stamp, even if something
                    // upstream has set the property on a detached instance.
                    entry.Property(nameof(AuditableEntity.CreatedAtUtc)).IsModified = false;
                    entry.Entity.UpdatedAtUtc = now;
                    break;
            }
        }
    }
}
