using InfraSphere.Application.Abstractions;
using InfraSphere.Domain.Constants;
using InfraSphere.Domain.Entities;
using InfraSphere.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace InfraSphere.Infrastructure.Persistence.Seed;

/// <summary>
/// Options for the bootstrap administrator, bound from the <c>Seed</c> configuration section.
/// </summary>
public sealed class SeedOptions
{
    public const string SectionName = "Seed";

    /// <summary>
    /// When set, and only when the users table is empty, an account with this address is
    /// created and given the System Administrator role. It is how a brand-new estate gets
    /// its first sign-in.
    /// </summary>
    public string? AdministratorEmail { get; set; }

    /// <summary>
    /// Supply from a secret store or environment variable, never from a checked-in
    /// appsettings file. It is used once and never read again.
    /// </summary>
    public string? AdministratorPassword { get; set; }

    public string AdministratorFirstName { get; set; } = "System";

    public string AdministratorLastName { get; set; } = "Administrator";

    /// <summary>
    /// Creates a sample site with a small location tree and a starter category tree, so a
    /// fresh development database has somewhere to register assets. Development
    /// convenience only; does nothing once any site exists.
    /// </summary>
    public bool SeedDemoData { get; set; }
}

/// <summary>
/// Brings the database's reference data in line with the code on every startup.
/// </summary>
/// <remarks>
/// Idempotent and additive by design:
/// <list type="bullet">
/// <item>Permissions are reconciled from <see cref="Permissions.All"/> — missing ones are
/// inserted and descriptions refreshed, so adding a permission in code needs no migration.</item>
/// <item>Roles are created if absent. A role that already exists is left alone, including
/// its permissions: an administrator's deliberate re-permissioning must survive the next
/// deployment, so the seeder grants a role's default permissions only when it creates
/// that role.</item>
/// <item>Nothing is ever deleted. A permission removed from the catalogue stays in the
/// database until someone removes it on purpose, because dropping it would silently
/// revoke access.</item>
/// </list>
/// </remarks>
public sealed class DatabaseSeeder
{
    private readonly InfraSphereDbContext _db;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IDateTimeProvider _clock;
    private readonly SeedOptions _options;
    private readonly ILogger<DatabaseSeeder> _logger;

    public DatabaseSeeder(
        InfraSphereDbContext db,
        IPasswordHasher passwordHasher,
        IDateTimeProvider clock,
        SeedOptions options,
        ILogger<DatabaseSeeder> logger)
    {
        _db = db;
        _passwordHasher = passwordHasher;
        _clock = clock;
        _options = options;
        _logger = logger;
    }

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        await SeedPermissionsAsync(cancellationToken);
        await SeedRolesAsync(cancellationToken);
        await SeedAdministratorAsync(cancellationToken);
        await SeedHelpdeskDefaultsAsync(cancellationToken);

        if (_options.SeedDemoData)
        {
            await SeedDemoDataAsync(cancellationToken);
        }
    }

    private async Task SeedPermissionsAsync(CancellationToken cancellationToken)
    {
        var existing = await _db.Permissions.ToDictionaryAsync(p => p.Name, StringComparer.Ordinal, cancellationToken);
        var now = _clock.UtcNow;
        var added = 0;
        var updated = 0;

        foreach (var definition in Permissions.All)
        {
            if (existing.TryGetValue(definition.Name, out var permission))
            {
                // Keep the help text and module in step with the code without touching the
                // grants that reference this row.
                if (permission.Module != definition.Module || permission.Description != definition.Description)
                {
                    permission.Module = definition.Module;
                    permission.Description = definition.Description;
                    updated++;
                }

                continue;
            }

            _db.Permissions.Add(new Permission
            {
                Id = Guid.NewGuid(),
                Name = definition.Name,
                Module = definition.Module,
                Description = definition.Description,
                CreatedAtUtc = now
            });

            added++;
        }

        if (added > 0 || updated > 0)
        {
            await _db.SaveChangesAsync(cancellationToken);
            _logger.LogInformation("Permission catalogue reconciled: {Added} added, {Updated} updated.", added, updated);
        }
    }

    private async Task SeedRolesAsync(CancellationToken cancellationToken)
    {
        var existingRoles = await _db.Roles.ToDictionaryAsync(r => r.NormalizedName, StringComparer.Ordinal, cancellationToken);
        var permissionsByName = await _db.Permissions.ToDictionaryAsync(p => p.Name, StringComparer.Ordinal, cancellationToken);
        var now = _clock.UtcNow;
        var created = 0;

        foreach (var definition in SystemRoles.All)
        {
            var normalizedName = definition.Name.ToUpperInvariant();
            if (existingRoles.ContainsKey(normalizedName))
            {
                continue;
            }

            var role = new Role
            {
                Id = Guid.NewGuid(),
                Name = definition.Name,
                NormalizedName = normalizedName,
                Description = definition.Description,
                IsSystemRole = true,
                CreatedAtUtc = now
            };

            foreach (var permissionName in definition.Permissions)
            {
                if (!permissionsByName.TryGetValue(permissionName, out var permission))
                {
                    // Should be unreachable: permissions are reconciled first. Log rather
                    // than throw, so one bad name cannot stop the API from starting.
                    _logger.LogWarning(
                        "Role {Role} references unknown permission {Permission}; skipping that grant.",
                        definition.Name,
                        permissionName);
                    continue;
                }

                role.RolePermissions.Add(new RolePermission
                {
                    RoleId = role.Id,
                    PermissionId = permission.Id,
                    GrantedAtUtc = now
                });
            }

            _db.Roles.Add(role);
            created++;
        }

        if (created > 0)
        {
            await _db.SaveChangesAsync(cancellationToken);
            _logger.LogInformation("Seeded {Count} system role(s).", created);
        }
    }

    private async Task SeedAdministratorAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_options.AdministratorEmail) || string.IsNullOrWhiteSpace(_options.AdministratorPassword))
        {
            return;
        }

        // Only ever on a genuinely empty estate. Once a single account exists, the
        // configured credentials are ignored, so leaving them set in an environment
        // variable cannot silently recreate a back door.
        if (await _db.Users.AnyAsync(cancellationToken))
        {
            return;
        }

        var adminRole = await _db.Roles
            .FirstOrDefaultAsync(r => r.NormalizedName == SystemRoles.SystemAdministrator.ToUpperInvariant(), cancellationToken);

        if (adminRole is null)
        {
            _logger.LogError("Cannot seed the bootstrap administrator: the System Administrator role is missing.");
            return;
        }

        var now = _clock.UtcNow;
        var email = _options.AdministratorEmail.Trim();

        var admin = new User
        {
            Id = Guid.NewGuid(),
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            EmailConfirmed = true,
            PasswordHash = _passwordHasher.Hash(_options.AdministratorPassword),
            SecurityStamp = Guid.NewGuid(),
            FirstName = _options.AdministratorFirstName,
            LastName = _options.AdministratorLastName,
            Status = UserStatus.Active,
            PasswordChangedAtUtc = now,
            CreatedAtUtc = now
        };

        admin.UserRoles.Add(new UserRole { UserId = admin.Id, RoleId = adminRole.Id, AssignedAtUtc = now });

        _db.Users.Add(admin);
        await _db.SaveChangesAsync(cancellationToken);

        _logger.LogWarning(
            "Seeded bootstrap administrator {Email}. Sign in and change this password now — the configured value should then be removed.",
            email);
    }
    /// <summary>
    /// A sample site, a building with two floors and a plant room, and a starter category
    /// tree. Skipped entirely once any site or category exists, so it never mixes sample
    /// data into an estate someone has started configuring.
    /// </summary>
    private async Task SeedDemoDataAsync(CancellationToken cancellationToken)
    {
        if (await _db.Sites.AnyAsync(cancellationToken) || await _db.AssetCategories.AnyAsync(cancellationToken))
        {
            return;
        }

        var site = new Site
        {
            Id = Guid.NewGuid(),
            Code = "PHX-01",
            Name = "Phoenix Campus",
            AddressLine1 = "100 Sample Way",
            City = "Phoenix",
            State = "AZ",
            Country = "United States",
            TimezoneId = "America/Phoenix",
            IsActive = true
        };

        _db.Sites.Add(site);

        Location AddLocation(Location? parent, LocationType type, string code, string name)
        {
            var location = new Location
            {
                Id = Guid.NewGuid(),
                SiteId = site.Id,
                ParentLocationId = parent?.Id,
                Type = type,
                Code = code,
                Name = name,
                Path = Location.BuildPath(parent, code),
                Depth = parent is null ? 0 : parent.Depth + 1,
                IsActive = true
            };

            _db.Locations.Add(location);
            return location;
        }

        var building = AddLocation(null, LocationType.Building, "B1", "Building 1");
        AddLocation(building, LocationType.Floor, "B1-01", "Ground floor");
        AddLocation(building, LocationType.Floor, "B1-02", "First floor");
        AddLocation(building, LocationType.Room, "B1-PLANT", "Plant room");

        AssetCategory AddCategory(AssetCategory? parent, string code, string name, AssetCriticality? criticality = null, int? lifeMonths = null)
        {
            var category = new AssetCategory
            {
                Id = Guid.NewGuid(),
                ParentCategoryId = parent?.Id,
                Code = code,
                Name = name,
                Path = AssetCategory.BuildPath(parent, code),
                Depth = parent is null ? 0 : parent.Depth + 1,
                DefaultCriticality = criticality,
                ExpectedLifeMonths = lifeMonths,
                IsActive = true
            };

            _db.AssetCategories.Add(category);
            return category;
        }

        var hvac = AddCategory(null, "HVAC", "HVAC", AssetCriticality.High);
        AddCategory(hvac, "CHILLER", "Chillers", AssetCriticality.High, 240);
        AddCategory(hvac, "AHU", "Air handling units", AssetCriticality.Medium, 180);
        var electrical = AddCategory(null, "ELEC", "Electrical", AssetCriticality.High);
        AddCategory(electrical, "GENSET", "Generators", AssetCriticality.Critical, 300);
        AddCategory(null, "FIRE", "Fire systems", AssetCriticality.Critical, 180);
        AddCategory(null, "LIFT", "Lifts and escalators", AssetCriticality.Critical, 300);

        await _db.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Seeded demo data: site {SiteCode} with sample locations and asset categories.", site.Code);
    }
    /// <summary>
    /// Starter helpdesk categories and estate-wide SLA targets, so the first person to
    /// raise a ticket has something to choose and the helpdesk has a clock to work to.
    /// Only on a helpdesk with no categories at all; edits afterwards are never undone.
    /// </summary>
    private async Task SeedHelpdeskDefaultsAsync(CancellationToken cancellationToken)
    {
        if (await _db.RequestCategories.AnyAsync(cancellationToken))
        {
            return;
        }

        (string Code, string Name, WorkOrderPriority Priority)[] categories =
        {
            ("HVAC", "Heating, cooling and ventilation", WorkOrderPriority.High),
            ("ELEC", "Electrical and lighting", WorkOrderPriority.Medium),
            ("PLUMB", "Plumbing, leaks and washrooms", WorkOrderPriority.High),
            ("CLEAN", "Cleaning and waste", WorkOrderPriority.Low),
            ("SEC", "Security and access", WorkOrderPriority.High),
            ("OTHER", "Something else", WorkOrderPriority.Medium)
        };

        foreach (var (code, name, priority) in categories)
        {
            _db.RequestCategories.Add(new RequestCategory { Id = Guid.NewGuid(), Code = code, Name = name, DefaultPriority = priority, IsActive = true });
        }

        (WorkOrderPriority Priority, int Response, int Resolution)[] targets =
        {
            (WorkOrderPriority.Urgent, 15, 4 * 60),
            (WorkOrderPriority.High, 60, 24 * 60),
            (WorkOrderPriority.Medium, 4 * 60, 3 * 24 * 60),
            (WorkOrderPriority.Low, 24 * 60, 10 * 24 * 60)
        };

        foreach (var (priority, response, resolution) in targets)
        {
            _db.SlaPolicies.Add(new SlaPolicy { Id = Guid.NewGuid(), Priority = priority, ResponseMinutes = response, ResolutionMinutes = resolution });
        }

        await _db.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Seeded default helpdesk categories and SLA policies.");
    }
}
