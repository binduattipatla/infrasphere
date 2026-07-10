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

    /// <summary>Creates a sample site and a user per role. Development convenience only.</summary>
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
}
