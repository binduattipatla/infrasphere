using InfraSphere.Application.Common;
using InfraSphere.Application.Services;
using InfraSphere.Domain.Constants;
using InfraSphere.Domain.Entities;
using InfraSphere.Domain.Enums;
using InfraSphere.UnitTests.Fakes;

namespace InfraSphere.UnitTests;

/// <summary>
/// Wires the site, category, location and asset services over the in-memory fakes, with
/// the real <see cref="SiteScopeProvider"/> deciding what the caller can see.
/// </summary>
/// <remarks>
/// Services are built fresh on every access, because the scope provider remembers its
/// answer for the life of a request: a test that switches identity mid-way is two
/// requests, and should get two scopes.
/// </remarks>
public sealed class AssetTestHarness
{
    /// <summary>Everything the Assets module and site administration need, without global scope.</summary>
    private static readonly string[] AssetPermissions =
    {
        Permissions.Assets.Read,
        Permissions.Assets.Create,
        Permissions.Assets.Update,
        Permissions.Assets.Retire,
        Permissions.Assets.Transfer,
        Permissions.Assets.ManageCategories,
        Permissions.Sites.Read,
        Permissions.Sites.Manage
    };

    public AssetTestHarness()
    {
        Store = new FakeStore().SeedCatalogue();
        AssetStore = new FakeAssetStore(Store);
        MaintenanceStore = new FakeMaintenanceStore(AssetStore);
    }

    public FakeMaintenanceStore MaintenanceStore { get; }

    public FakeComplianceStore ComplianceStore { get; } = new();

    public ComplianceService Compliance => new(
        new FakeComplianceRepository(ComplianceStore),
        new FakeAuditTrailRepository(),
        new FakeAssetRepository(AssetStore),
        new FakeSiteRepository(Store),
        new FakeUserRepository(Store),
        WorkOrders,
        Scope(),
        new FakeUnitOfWork(Store),
        Clock,
        new FakeAuditLogger(Store),
        CurrentUser);

    public SpaceService Space => new(
        new FakeSpaceRepository(ComplianceStore, AssetStore),
        new FakeLocationRepository(AssetStore),
        new FakeSiteRepository(Store),
        new FakeUserRepository(Store),
        Scope(),
        new FakeUnitOfWork(Store),
        Clock,
        new FakeAuditLogger(Store),
        CurrentUser);

    public FakeHelpdeskStore HelpdeskStore { get; } = new();

    public HelpdeskOptions HelpdeskOptions { get; } = new();

    public ServiceRequestLink ServiceRequestLink => new(new FakeServiceRequestRepository(HelpdeskStore), CurrentUser);

    public ServiceRequestService Helpdesk => new(
        new FakeServiceRequestRepository(HelpdeskStore),
        new FakeHelpdeskConfigurationRepository(HelpdeskStore),
        new FakeHelpdeskAgentDirectory(Store),
        new FakeSiteRepository(Store),
        new FakeLocationRepository(AssetStore),
        new FakeAssetRepository(AssetStore),
        WorkOrders,
        Scope(),
        new FakeUnitOfWork(Store),
        Clock,
        new FakeAuditLogger(Store),
        CurrentUser);

    public HelpdeskConfigurationService HelpdeskConfiguration => new(
        new FakeHelpdeskConfigurationRepository(HelpdeskStore),
        new FakeUnitOfWork(Store),
        new FakeAuditLogger(Store),
        CurrentUser);

    public HelpdeskHousekeeping HelpdeskHousekeeping => new(new FakeServiceRequestRepository(HelpdeskStore), new FakeUnitOfWork(Store), HelpdeskOptions);

    public RequestCategory GivenRequestCategory(string code, WorkOrderPriority defaultPriority = WorkOrderPriority.Medium, bool isActive = true)
    {
        var category = new RequestCategory { Id = Guid.NewGuid(), Code = code, Name = code, DefaultPriority = defaultPriority, IsActive = isActive };
        HelpdeskStore.Categories.Add(category);
        return category;
    }

    public SlaPolicy GivenSlaPolicy(WorkOrderPriority priority, int responseMinutes, int resolutionMinutes, RequestCategory? category = null)
    {
        var policy = new SlaPolicy { Id = Guid.NewGuid(), CategoryId = category?.Id, Priority = priority, ResponseMinutes = responseMinutes, ResolutionMinutes = resolutionMinutes };
        HelpdeskStore.Policies.Add(policy);
        return policy;
    }

    public List<Vendor> Vendors { get; } = new();

    public List<VendorEvaluation> Evaluations { get; } = new();

    public FakeVendorRepository VendorRepository => new(Vendors, Evaluations, MaintenanceStore);

    /// <summary>The real vendor access, over the fake vendor store — not the hand-wired stand-in.</summary>
    public VendorAccess VendorAccess => new(VendorRepository, CurrentUser);

    public VendorService VendorsService => new(
        VendorRepository,
        new FakeUserRepository(Store),
        new FakeSiteRepository(Store),
        VendorAccess,
        new FakeUnitOfWork(Store),
        Clock,
        new FakeAuditLogger(Store),
        CurrentUser);

    /// <summary>A work-order service whose vendor rules come from the real vendor register.</summary>
    public WorkOrderService WorkOrdersWithVendors => new(
        new FakeWorkOrderRepository(MaintenanceStore),
        new FakeAssetRepository(AssetStore),
        new FakeLocationRepository(AssetStore),
        new FakeSiteRepository(Store),
        new FakeAssigneeDirectory(Store),
        Scope(),
        new FakeUnitOfWork(Store),
        Clock,
        new FakeAuditLogger(Store),
        CurrentUser,
        MaintenanceOptions,
        VendorAccess,
        ServiceRequestLink);

    public Vendor GivenVendor(string code, VendorStatus status = VendorStatus.Active, DateOnly? insuredUntil = null)
    {
        var vendor = new Vendor
        {
            Id = Guid.NewGuid(),
            Code = code,
            Name = $"{code} Ltd",
            Status = status,
            InsuranceExpiresOn = insuredUntil ?? DateOnly.FromDateTime(Clock.UtcNow).AddYears(1)
        };

        Vendors.Add(vendor);
        return vendor;
    }

    public MaintenanceOptions MaintenanceOptions { get; } = new() { ApprovalThreshold = 5000m };

    public WorkOrderService WorkOrders => new(
        new FakeWorkOrderRepository(MaintenanceStore),
        new FakeAssetRepository(AssetStore),
        new FakeLocationRepository(AssetStore),
        new FakeSiteRepository(Store),
        new FakeAssigneeDirectory(Store),
        Scope(),
        new FakeUnitOfWork(Store),
        Clock,
        new FakeAuditLogger(Store),
        CurrentUser,
        MaintenanceOptions,
        new FakeVendorAccess(MaintenanceStore, CurrentUser),
        ServiceRequestLink);

    public PpmGenerator Generator => new(
        new FakeMaintenancePlanRepository(MaintenanceStore),
        new FakeWorkOrderRepository(MaintenanceStore),
        new FakeAssetRepository(AssetStore),
        new FakeAssetCategoryRepository(AssetStore),
        new FakeUnitOfWork(Store));

    public MaintenancePlanService Plans => new(
        new FakeMaintenancePlanRepository(MaintenanceStore),
        new FakeAssetRepository(AssetStore),
        new FakeAssetCategoryRepository(AssetStore),
        new FakeSiteRepository(Store),
        Scope(),
        Generator,
        new FakeUnitOfWork(Store),
        Clock,
        new FakeAuditLogger(Store),
        CurrentUser);

    public FakeStore Store { get; }

    public FakeAssetStore AssetStore { get; }

    public FakeClock Clock { get; } = new();

    public FakeCurrentUser CurrentUser { get; } = new();

    public AssetService Assets => new(
        new FakeAssetRepository(AssetStore),
        new FakeAssetCategoryRepository(AssetStore),
        new FakeLocationRepository(AssetStore),
        new FakeSiteRepository(Store),
        Scope(),
        new FakeUnitOfWork(Store),
        Clock,
        new FakeAuditLogger(Store),
        CurrentUser);

    public AssetCategoryService Categories => new(new FakeAssetCategoryRepository(AssetStore), new FakeUnitOfWork(Store));

    public LocationService Locations => new(
        new FakeLocationRepository(AssetStore),
        new FakeSiteRepository(Store),
        Scope(),
        new FakeUnitOfWork(Store));

    public SiteService Sites => new(new FakeSiteRepository(Store), Scope(), new FakeUnitOfWork(Store), new FakeAuditLogger(Store), CurrentUser);

    public SiteScopeProvider Scope() => new(CurrentUser, new FakeSiteRepository(Store));

    public IEnumerable<AssetLifecycleEvent> EventsFor(Asset asset) => AssetStore.Events.Where(e => e.AssetId == asset.Id);

    public bool Audited(string eventType) => Store.AuditEntries.Any(e => e.EventType == eventType);

    // -----------------------------------------------------------------
    // Identity
    // -----------------------------------------------------------------

    /// <summary>Acts as someone holding every asset permission, scoped to <paramref name="sites"/>.</summary>
    public User ActingAt(params Site[] sites)
    {
        var user = Store.AddUser($"user{Store.Users.Count}@infrasphere.io", "unused");
        user.PrimarySiteId = sites.FirstOrDefault()?.Id;

        foreach (var site in sites.Skip(1))
        {
            user.UserSites.Add(new UserSite { UserId = user.Id, SiteId = site.Id, User = user, Site = site });
        }

        CurrentUser.UserId = user.Id;
        CurrentUser.Email = user.Email;
        CurrentUser.Permissions = AssetPermissions;
        return user;
    }

    /// <summary>
    /// Acts as a real user holding <paramref name="role"/>, at <paramref name="sites"/>. The
    /// user is in the store with that role, so they are also a valid assignee if the role
    /// can complete maintenance.
    /// </summary>
    public User ActingAsRole(string role, params Site[] sites)
    {
        var user = GivenUserWithRole(role, sites);
        ActAs(user);
        return user;
    }

    /// <summary>A user holding <paramref name="role"/>, assigned to <paramref name="sites"/>, without signing in as them.</summary>
    public User GivenUserWithRole(string role, params Site[] sites)
    {
        var user = Store.AddUser($"{role.Replace(' ', '.').ToLowerInvariant()}{Store.Users.Count}@infrasphere.io", "unused", role);
        user.PrimarySiteId = sites.FirstOrDefault()?.Id;
        foreach (var site in sites.Skip(1))
        {
            user.UserSites.Add(new UserSite { UserId = user.Id, SiteId = site.Id, User = user, Site = site });
        }

        return user;
    }

    /// <summary>Switches the current identity to <paramref name="user"/>, with their roles' permissions.</summary>
    public void ActAs(User user)
    {
        CurrentUser.UserId = user.Id;
        CurrentUser.Email = user.Email;
        CurrentUser.Permissions = user.UserRoles
            .SelectMany(ur => ur.Role.RolePermissions)
            .Select(rp => rp.Permission.Name)
            .Distinct()
            .ToArray();
    }

    /// <summary>Acts as someone holding every asset permission and <c>platform.global_scope</c>.</summary>
    public User ActingGlobally()
    {
        var user = ActingAt();
        CurrentUser.Permissions = AssetPermissions.Append(Permissions.Platform.GlobalScope).ToArray();
        return user;
    }

    // -----------------------------------------------------------------
    // Data
    // -----------------------------------------------------------------

    public Site GivenSite(string code, bool isActive = true)
    {
        var site = new Site { Id = Guid.NewGuid(), Code = code, Name = $"{code} campus", TimezoneId = "UTC", IsActive = isActive };
        Store.Sites.Add(site);
        return site;
    }

    public AssetCategory GivenCategory(string code, AssetCategory? parent = null, AssetCriticality? defaultCriticality = null, bool isActive = true)
    {
        var category = new AssetCategory
        {
            Id = Guid.NewGuid(),
            ParentCategoryId = parent?.Id,
            Code = code,
            Name = code,
            Path = AssetCategory.BuildPath(parent, code),
            Depth = parent is null ? 0 : parent.Depth + 1,
            DefaultCriticality = defaultCriticality,
            IsActive = isActive
        };

        AssetStore.Categories.Add(category);
        return category;
    }

    public Location GivenLocation(Site site, string code, Location? parent = null, bool isActive = true)
    {
        var location = new Location
        {
            Id = Guid.NewGuid(),
            SiteId = site.Id,
            ParentLocationId = parent?.Id,
            Type = parent is null ? LocationType.Building : LocationType.Room,
            Code = code,
            Name = code,
            Path = Location.BuildPath(parent, code),
            Depth = parent is null ? 0 : parent.Depth + 1,
            IsActive = isActive
        };

        AssetStore.Locations.Add(location);
        return location;
    }

    public Asset GivenAsset(
        Site site,
        AssetCategory category,
        string tag,
        AssetStatus status = AssetStatus.InService,
        Location? location = null,
        Asset? parent = null)
    {
        var asset = new Asset
        {
            Id = Guid.NewGuid(),
            AssetTag = tag,
            Name = tag,
            SiteId = site.Id,
            CategoryId = category.Id,
            LocationId = location?.Id,
            ParentAssetId = parent?.Id,
            Status = status,
            RetiredAtUtc = status is AssetStatus.Retired or AssetStatus.Disposed ? Clock.UtcNow : null,
            DisposedAtUtc = status is AssetStatus.Disposed ? Clock.UtcNow : null
        };

        AssetStore.Assets.Add(asset);
        return asset;
    }
}
