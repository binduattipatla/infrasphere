using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Roles;
using InfraSphere.Domain.Constants;
using InfraSphere.Domain.Entities;

namespace InfraSphere.Application.Services;

/// <summary>
/// Role administration: what roles exist and what each one may do.
/// </summary>
/// <remarks>
/// Seeded roles (<see cref="Role.IsSystemRole"/>) can be re-permissioned but not renamed
/// or deleted — configuration references them by name, so renaming one silently breaks
/// that reference. Permission grants are validated against
/// <see cref="Permissions.All"/> before they reach the database, so a typo becomes a 400
/// rather than a permission nobody will ever hold.
/// </remarks>
public sealed class RoleService : IRoleService
{
    private readonly IRoleRepository _roles;
    private readonly IUserRepository _users;
    private readonly IPermissionRepository _permissions;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IDateTimeProvider _clock;
    private readonly IAuditLogger _audit;
    private readonly ICurrentUser _currentUser;

    public RoleService(
        IRoleRepository roles,
        IUserRepository users,
        IPermissionRepository permissions,
        IUnitOfWork unitOfWork,
        IDateTimeProvider clock,
        IAuditLogger audit,
        ICurrentUser currentUser)
    {
        _roles = roles;
        _users = users;
        _permissions = permissions;
        _unitOfWork = unitOfWork;
        _clock = clock;
        _audit = audit;
        _currentUser = currentUser;
    }

    public async Task<Result<IReadOnlyList<RoleSummaryResponse>>> ListAsync(CancellationToken cancellationToken = default)
    {
        var roles = await _roles.ListAllAsync(cancellationToken);
        var userCounts = await _roles.CountUsersByRoleAsync(cancellationToken);

        var summaries = roles
            .Select(role => new RoleSummaryResponse
            {
                Id = role.Id,
                Name = role.Name,
                Description = role.Description,
                IsSystemRole = role.IsSystemRole,
                UserCount = userCounts.TryGetValue(role.Id, out var count) ? count : 0,
                PermissionCount = role.RolePermissions.Count
            })
            .OrderBy(r => r.Name, StringComparer.Ordinal)
            .ToList();

        return Result<IReadOnlyList<RoleSummaryResponse>>.Success(summaries);
    }

    public async Task<Result<RoleDetailResponse>> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var role = await _roles.FindByIdWithPermissionsAsync(id, cancellationToken);
        if (role is null)
        {
            return Result<RoleDetailResponse>.NotFound(ErrorCodes.RoleNotFound, "That role does not exist.");
        }

        var userCount = await _roles.CountUsersAsync(id, cancellationToken);
        return Result<RoleDetailResponse>.Success(MapDetail(role, userCount));
    }

    public async Task<Result<RoleDetailResponse>> CreateAsync(CreateRoleRequest request, CancellationToken cancellationToken = default)
    {
        var name = request.Name.Trim();
        var normalizedName = Normalize(name);

        if (await _roles.NameExistsAsync(normalizedName, null, cancellationToken))
        {
            return Result<RoleDetailResponse>.Conflict(ErrorCodes.RoleNameAlreadyInUse, "A role with that name already exists.");
        }

        var permissionsResult = await ResolvePermissionsAsync(request.Permissions, cancellationToken);
        if (!permissionsResult.Succeeded)
        {
            return Result<RoleDetailResponse>.Invalid(permissionsResult.Code!, permissionsResult.Message!, permissionsResult.Errors);
        }

        var now = _clock.UtcNow;
        var role = new Role
        {
            Id = Guid.NewGuid(),
            Name = name,
            NormalizedName = normalizedName,
            Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
            IsSystemRole = false
        };

        foreach (var permission in permissionsResult.Value!)
        {
            role.RolePermissions.Add(new RolePermission
            {
                RoleId = role.Id,
                PermissionId = permission.Id,
                GrantedAtUtc = now
            });
        }

        _roles.Add(role);

        _audit.Write(new AuditEntry
        {
            EventType = AuditEvents.RoleCreated,
            UserId = _currentUser.UserId,
            ActorEmail = _currentUser.Email,
            EntityType = nameof(Role),
            EntityId = role.Id.ToString(),
            Details = new Dictionary<string, object?>
            {
                ["name"] = role.Name,
                ["permissions"] = permissionsResult.Value!.Select(p => p.Name).OrderBy(n => n).ToArray()
            }
        });

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return await ReloadDetailAsync(role.Id, cancellationToken);
    }

    public async Task<Result<RoleDetailResponse>> UpdateAsync(Guid id, UpdateRoleRequest request, CancellationToken cancellationToken = default)
    {
        var role = await _roles.FindByIdAsync(id, cancellationToken);
        if (role is null)
        {
            return Result<RoleDetailResponse>.NotFound(ErrorCodes.RoleNotFound, "That role does not exist.");
        }

        var name = request.Name.Trim();
        var normalizedName = Normalize(name);

        if (role.IsSystemRole && !string.Equals(role.NormalizedName, normalizedName, StringComparison.Ordinal))
        {
            return Result<RoleDetailResponse>.Forbidden(
                ErrorCodes.SystemRoleImmutable,
                "Built-in roles cannot be renamed. You can still change their description and permissions.");
        }

        if (await _roles.NameExistsAsync(normalizedName, id, cancellationToken))
        {
            return Result<RoleDetailResponse>.Conflict(ErrorCodes.RoleNameAlreadyInUse, "A role with that name already exists.");
        }

        role.Name = name;
        role.NormalizedName = normalizedName;
        role.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        role.UpdatedAtUtc = _clock.UtcNow;

        _audit.Write(new AuditEntry
        {
            EventType = AuditEvents.RoleUpdated,
            UserId = _currentUser.UserId,
            ActorEmail = _currentUser.Email,
            EntityType = nameof(Role),
            EntityId = role.Id.ToString()
        });

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return await ReloadDetailAsync(role.Id, cancellationToken);
    }

    public async Task<Result<RoleDetailResponse>> UpdatePermissionsAsync(Guid id, UpdateRolePermissionsRequest request, CancellationToken cancellationToken = default)
    {
        var role = await _roles.FindByIdWithPermissionsAsync(id, cancellationToken);
        if (role is null)
        {
            return Result<RoleDetailResponse>.NotFound(ErrorCodes.RoleNotFound, "That role does not exist.");
        }

        var permissionsResult = await ResolvePermissionsAsync(request.Permissions, cancellationToken);
        if (!permissionsResult.Succeeded)
        {
            return Result<RoleDetailResponse>.Invalid(permissionsResult.Code!, permissionsResult.Message!, permissionsResult.Errors);
        }

        var target = permissionsResult.Value!;
        var targetIds = target.Select(p => p.Id).ToHashSet();

        // The same guard UserService applies to a user, applied to the role: taking
        // users.assign_roles away from the only role that grants it to an active account
        // leaves an estate nobody can administer.
        var grantsAssignRoles = role.RolePermissions.Any(rp =>
            rp.Permission is not null && rp.Permission.Name == Permissions.Users.AssignRoles);
        var keepsAssignRoles = target.Any(p => p.Name == Permissions.Users.AssignRoles);

        if (grantsAssignRoles && !keepsAssignRoles)
        {
            var remaining = await _users.CountActiveUsersWithPermissionOutsideRoleAsync(
                Permissions.Users.AssignRoles,
                role.Id,
                cancellationToken);

            if (remaining == 0)
            {
                return Result<RoleDetailResponse>.Forbidden(
                    ErrorCodes.LastAdministrator,
                    "This role is the only one giving an active account the ability to manage roles. Grant that ability through another role first.");
            }
        }
        var previous = role.RolePermissions
            .Where(rp => rp.Permission is not null)
            .Select(rp => rp.Permission.Name)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();

        var now = _clock.UtcNow;

        foreach (var existing in role.RolePermissions.Where(rp => !targetIds.Contains(rp.PermissionId)).ToList())
        {
            role.RolePermissions.Remove(existing);
        }

        var currentIds = role.RolePermissions.Select(rp => rp.PermissionId).ToHashSet();
        foreach (var permission in target.Where(p => !currentIds.Contains(p.Id)))
        {
            role.RolePermissions.Add(new RolePermission
            {
                RoleId = role.Id,
                PermissionId = permission.Id,
                GrantedAtUtc = now
            });
        }

        role.UpdatedAtUtc = now;

        _audit.Write(new AuditEntry
        {
            EventType = AuditEvents.RolePermissionsChanged,
            UserId = _currentUser.UserId,
            ActorEmail = _currentUser.Email,
            EntityType = nameof(Role),
            EntityId = role.Id.ToString(),
            Details = new Dictionary<string, object?>
            {
                ["from"] = previous,
                ["to"] = target.Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray()
            }
        });

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        // Note: users holding this role keep their current access token until it expires.
        // The access-token lifetime is deliberately short (15 minutes by default) so a
        // permission change propagates quickly without a token blacklist.
        return await ReloadDetailAsync(role.Id, cancellationToken);
    }

    public async Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var role = await _roles.FindByIdAsync(id, cancellationToken);
        if (role is null)
        {
            return Result.NotFound(ErrorCodes.RoleNotFound, "That role does not exist.");
        }

        if (role.IsSystemRole)
        {
            return Result.Forbidden(ErrorCodes.SystemRoleImmutable, "Built-in roles cannot be deleted.");
        }

        var userCount = await _roles.CountUsersAsync(id, cancellationToken);
        if (userCount > 0)
        {
            // Deleting would cascade the assignments away and silently strip access from
            // people who still need it. Make the caller reassign them first.
            return Result.Conflict(
                ErrorCodes.RoleInUse,
                $"This role is assigned to {userCount} user(s). Reassign them before deleting it.");
        }

        _roles.Remove(role);

        _audit.Write(new AuditEntry
        {
            EventType = AuditEvents.RoleDeleted,
            UserId = _currentUser.UserId,
            ActorEmail = _currentUser.Email,
            EntityType = nameof(Role),
            EntityId = role.Id.ToString(),
            Details = new Dictionary<string, object?> { ["name"] = role.Name }
        });

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    public async Task<Result<IReadOnlyList<PermissionModuleResponse>>> ListPermissionsAsync(CancellationToken cancellationToken = default)
    {
        var permissions = await _permissions.ListAllAsync(cancellationToken);

        // Preserve the catalogue's declared module order rather than sorting
        // alphabetically — Platform first, then the operational modules, which is the
        // order the admin UI reads best in.
        var moduleOrder = Permissions.All
            .Select(p => p.Module)
            .Distinct(StringComparer.Ordinal)
            .Select((module, index) => (module, index))
            .ToDictionary(x => x.module, x => x.index, StringComparer.Ordinal);

        var grouped = permissions
            .GroupBy(p => p.Module, StringComparer.Ordinal)
            .OrderBy(g => moduleOrder.TryGetValue(g.Key, out var order) ? order : int.MaxValue)
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new PermissionModuleResponse
            {
                Module = g.Key,
                Permissions = g
                    .OrderBy(p => p.Name, StringComparer.Ordinal)
                    .Select(p => new PermissionResponse
                    {
                        Id = p.Id,
                        Name = p.Name,
                        Module = p.Module,
                        Description = p.Description
                    })
                    .ToList()
            })
            .ToList();

        return Result<IReadOnlyList<PermissionModuleResponse>>.Success(grouped);
    }

    // -----------------------------------------------------------------
    // Helpers
    // -----------------------------------------------------------------

    private async Task<Result<IReadOnlyList<Permission>>> ResolvePermissionsAsync(IReadOnlyList<string> names, CancellationToken cancellationToken)
    {
        if (names.Count == 0)
        {
            return Result<IReadOnlyList<Permission>>.Success(Array.Empty<Permission>());
        }

        var requested = names
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();

        // Check against the compiled catalogue first: it gives a precise error for a typo
        // without a database round trip, and stops an unknown name being persisted.
        var unknown = requested.Where(name => !Permissions.IsKnown(name)).ToList();
        if (unknown.Count > 0)
        {
            return Result<IReadOnlyList<Permission>>.Invalid(
                ErrorCodes.UnknownPermission,
                $"Unknown permission(s): {string.Join(", ", unknown)}.",
                new Dictionary<string, string[]> { ["permissions"] = unknown.ToArray() });
        }

        var found = await _permissions.FindByNamesAsync(requested, cancellationToken);
        if (found.Count != requested.Count)
        {
            // The name is in the catalogue but not in the database — the seeder has not
            // run since the permission was added.
            var foundNames = found.Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
            var missing = requested.Where(name => !foundNames.Contains(name)).ToArray();

            return Result<IReadOnlyList<Permission>>.Invalid(
                ErrorCodes.UnknownPermission,
                $"Permission(s) not present in the database: {string.Join(", ", missing)}. Restart the API to reconcile the permission catalogue.",
                new Dictionary<string, string[]> { ["permissions"] = missing });
        }

        return Result<IReadOnlyList<Permission>>.Success(found);
    }

    private static RoleDetailResponse MapDetail(Role role, int userCount) =>
        new()
        {
            Id = role.Id,
            Name = role.Name,
            Description = role.Description,
            IsSystemRole = role.IsSystemRole,
            UserCount = userCount,
            CreatedAtUtc = role.CreatedAtUtc,
            UpdatedAtUtc = role.UpdatedAtUtc,
            Permissions = role.RolePermissions
                .Where(rp => rp.Permission is not null)
                .Select(rp => rp.Permission.Name)
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToList()
        };

    private async Task<Result<RoleDetailResponse>> ReloadDetailAsync(Guid id, CancellationToken cancellationToken)
    {
        var role = await _roles.FindByIdWithPermissionsAsync(id, cancellationToken);
        if (role is null)
        {
            return Result<RoleDetailResponse>.NotFound(ErrorCodes.RoleNotFound, "That role does not exist.");
        }

        var userCount = await _roles.CountUsersAsync(id, cancellationToken);
        return Result<RoleDetailResponse>.Success(MapDetail(role, userCount));
    }

    private static string Normalize(string value) => value.Trim().ToUpperInvariant();
}
