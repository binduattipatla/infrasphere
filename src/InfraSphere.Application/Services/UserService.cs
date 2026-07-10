using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Users;
using InfraSphere.Domain.Constants;
using InfraSphere.Domain.Entities;
using InfraSphere.Domain.Enums;

namespace InfraSphere.Application.Services;

/// <summary>
/// Administrator-facing user management: the directory, account creation, and role and
/// status changes.
/// </summary>
/// <remarks>
/// Two guards run on every change of authority, and both exist because the alternative is
/// an estate nobody can administer:
/// <list type="bullet">
/// <item>An administrator cannot change their own roles or status. Privilege changes go
/// through a second person.</item>
/// <item>The last account able to assign roles cannot be stripped of that ability or
/// deactivated.</item>
/// </list>
/// </remarks>
public sealed class UserService : IUserService
{
    private readonly IUserRepository _users;
    private readonly IRoleRepository _roles;
    private readonly ISiteRepository _sites;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IDateTimeProvider _clock;
    private readonly IAuditLogger _audit;
    private readonly ICurrentUser _currentUser;
    private readonly AuthOptions _authOptions;

    public UserService(
        IUserRepository users,
        IRoleRepository roles,
        ISiteRepository sites,
        IUnitOfWork unitOfWork,
        IPasswordHasher passwordHasher,
        IDateTimeProvider clock,
        IAuditLogger audit,
        ICurrentUser currentUser,
        AuthOptions authOptions)
    {
        _users = users;
        _roles = roles;
        _sites = sites;
        _unitOfWork = unitOfWork;
        _passwordHasher = passwordHasher;
        _clock = clock;
        _audit = audit;
        _currentUser = currentUser;
        _authOptions = authOptions;
    }

    public async Task<Result<PagedResult<UserSummaryResponse>>> SearchAsync(UserSearchQuery query, CancellationToken cancellationToken = default)
    {
        var page = await _users.SearchAsync(query, cancellationToken);
        return Result<PagedResult<UserSummaryResponse>>.Success(page);
    }

    public async Task<Result<UserDetailResponse>> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var detail = await _users.GetDetailAsync(id, cancellationToken);
        return detail is null
            ? Result<UserDetailResponse>.NotFound(ErrorCodes.UserNotFound, "That user does not exist.")
            : Result<UserDetailResponse>.Success(detail);
    }

    public async Task<Result<UserDetailResponse>> CreateAsync(CreateUserRequest request, CancellationToken cancellationToken = default)
    {
        var email = request.Email.Trim();
        var normalizedEmail = Normalize(email);

        if (await _users.EmailExistsAsync(normalizedEmail, cancellationToken))
        {
            return Result<UserDetailResponse>.Conflict(ErrorCodes.EmailAlreadyInUse, "An account already exists for that email address.");
        }

        var employeeNumber = string.IsNullOrWhiteSpace(request.EmployeeNumber) ? null : request.EmployeeNumber.Trim();
        if (employeeNumber is not null && await _users.EmployeeNumberExistsAsync(employeeNumber, null, cancellationToken))
        {
            return Result<UserDetailResponse>.Conflict(ErrorCodes.EmployeeNumberAlreadyInUse, "That employee number is already assigned to another account.");
        }

        if (!string.IsNullOrEmpty(request.Password))
        {
            var policyFailures = _authOptions.PasswordPolicy.Validate(request.Password, email);
            if (policyFailures.Count > 0)
            {
                return Result<UserDetailResponse>.Invalid(
                    ErrorCodes.PasswordDoesNotMeetPolicy,
                    "The password does not meet the password policy.",
                    new Dictionary<string, string[]> { [nameof(request.Password)] = policyFailures.ToArray() });
            }
        }

        var rolesResult = await ResolveRolesAsync(request.Roles, cancellationToken);
        if (!rolesResult.Succeeded)
        {
            return Result<UserDetailResponse>.NotFound(rolesResult.Code!, rolesResult.Message!);
        }

        var sitesResult = await ResolveSitesAsync(request.SiteIds, request.PrimarySiteId, cancellationToken);
        if (!sitesResult.Succeeded)
        {
            return Result<UserDetailResponse>.NotFound(sitesResult.Code!, sitesResult.Message!);
        }

        var now = _clock.UtcNow;

        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = email,
            NormalizedEmail = normalizedEmail,
            // An administrator creating the account vouches for the address; the user is
            // not asked to confirm it a second time.
            EmailConfirmed = true,
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            PhoneNumber = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim(),
            JobTitle = string.IsNullOrWhiteSpace(request.JobTitle) ? null : request.JobTitle.Trim(),
            EmployeeNumber = employeeNumber,
            PrimarySiteId = request.PrimarySiteId,
            Status = UserStatus.Active,
            SecurityStamp = Guid.NewGuid()
        };

        if (string.IsNullOrEmpty(request.Password))
        {
            // No usable password. The account exists but cannot be signed into until the
            // user sets their own via forgot-password, so the administrator never handles
            // the user's credentials. The stored value is random and unguessable rather
            // than empty, so it cannot be matched by accident.
            user.PasswordHash = _passwordHasher.Hash(Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"));
        }
        else
        {
            user.PasswordHash = _passwordHasher.Hash(request.Password);
            user.PasswordChangedAtUtc = now;
        }

        foreach (var role in rolesResult.Value!)
        {
            user.UserRoles.Add(new UserRole
            {
                UserId = user.Id,
                RoleId = role.Id,
                AssignedAtUtc = now,
                AssignedByUserId = _currentUser.UserId
            });
        }

        foreach (var site in sitesResult.Value!)
        {
            user.UserSites.Add(new UserSite { UserId = user.Id, SiteId = site.Id, AssignedAtUtc = now });
        }

        _users.Add(user);

        _audit.Write(new AuditEntry
        {
            EventType = AuditEvents.UserCreated,
            UserId = _currentUser.UserId,
            ActorEmail = _currentUser.Email,
            EntityType = nameof(User),
            EntityId = user.Id.ToString(),
            Details = new Dictionary<string, object?>
            {
                ["email"] = user.Email,
                ["roles"] = rolesResult.Value!.Select(r => r.Name).ToArray(),
                ["passwordSetByAdministrator"] = !string.IsNullOrEmpty(request.Password)
            }
        });

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return await ReloadDetailAsync(user.Id, cancellationToken);
    }

    public async Task<Result<UserDetailResponse>> UpdateAsync(Guid id, UpdateUserRequest request, CancellationToken cancellationToken = default)
    {
        // The site assignments must be loaded: ReplaceSites diffs against them, and an
        // unloaded collection looks empty, which would re-insert every site already held.
        var user = await _users.FindByIdWithSitesAsync(id, cancellationToken);
        if (user is null)
        {
            return Result<UserDetailResponse>.NotFound(ErrorCodes.UserNotFound, "That user does not exist.");
        }

        var employeeNumber = string.IsNullOrWhiteSpace(request.EmployeeNumber) ? null : request.EmployeeNumber.Trim();
        if (employeeNumber is not null && await _users.EmployeeNumberExistsAsync(employeeNumber, id, cancellationToken))
        {
            return Result<UserDetailResponse>.Conflict(ErrorCodes.EmployeeNumberAlreadyInUse, "That employee number is already assigned to another account.");
        }

        var sitesResult = await ResolveSitesAsync(request.SiteIds, request.PrimarySiteId, cancellationToken);
        if (!sitesResult.Succeeded)
        {
            return Result<UserDetailResponse>.NotFound(sitesResult.Code!, sitesResult.Message!);
        }

        var now = _clock.UtcNow;

        user.FirstName = request.FirstName.Trim();
        user.LastName = request.LastName.Trim();
        user.PhoneNumber = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim();
        user.JobTitle = string.IsNullOrWhiteSpace(request.JobTitle) ? null : request.JobTitle.Trim();
        user.EmployeeNumber = employeeNumber;
        user.PrimarySiteId = request.PrimarySiteId;
        user.UpdatedAtUtc = now;

        ReplaceSites(user, sitesResult.Value!, now);

        _audit.Write(new AuditEntry
        {
            EventType = AuditEvents.UserUpdated,
            UserId = _currentUser.UserId,
            ActorEmail = _currentUser.Email,
            EntityType = nameof(User),
            EntityId = user.Id.ToString()
        });

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return await ReloadDetailAsync(user.Id, cancellationToken);
    }

    public async Task<Result<UserDetailResponse>> UpdateStatusAsync(Guid id, UpdateUserStatusRequest request, CancellationToken cancellationToken = default)
    {
        var user = await _users.FindByIdAsync(id, cancellationToken);
        if (user is null)
        {
            return Result<UserDetailResponse>.NotFound(ErrorCodes.UserNotFound, "That user does not exist.");
        }

        if (_currentUser.UserId == id)
        {
            return Result<UserDetailResponse>.Forbidden(
                ErrorCodes.CannotModifySelf,
                "You cannot change the status of your own account.");
        }

        var losingAccess = request.Status != UserStatus.Active && user.Status == UserStatus.Active;
        if (losingAccess)
        {
            var guard = await EnsureNotLastAdministratorAsync(id, cancellationToken);
            if (!guard.Succeeded)
            {
                return Result<UserDetailResponse>.Forbidden(guard.Code!, guard.Message!);
            }
        }

        var previous = user.Status;
        var now = _clock.UtcNow;

        user.Status = request.Status;
        user.UpdatedAtUtc = now;

        if (request.Status == UserStatus.Active)
        {
            // Reactivating clears a stale lockout, so the user is not locked out of an
            // account that was just restored to them.
            user.AccessFailedCount = 0;
            user.LockoutEndUtc = null;
        }
        else
        {
            // Losing access must take effect now, not when the current access token
            // happens to expire.
            user.SecurityStamp = Guid.NewGuid();
        }

        _audit.Write(new AuditEntry
        {
            EventType = AuditEvents.UserStatusChanged,
            UserId = _currentUser.UserId,
            ActorEmail = _currentUser.Email,
            EntityType = nameof(User),
            EntityId = user.Id.ToString(),
            Details = new Dictionary<string, object?>
            {
                ["from"] = previous.ToString(),
                ["to"] = request.Status.ToString(),
                ["reason"] = request.Reason
            }
        });

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return await ReloadDetailAsync(user.Id, cancellationToken);
    }

    public async Task<Result<UserDetailResponse>> AssignRolesAsync(Guid id, AssignRolesRequest request, CancellationToken cancellationToken = default)
    {
        var user = await _users.FindByIdWithAuthorizationAsync(id, cancellationToken);
        if (user is null)
        {
            return Result<UserDetailResponse>.NotFound(ErrorCodes.UserNotFound, "That user does not exist.");
        }

        if (_currentUser.UserId == id)
        {
            return Result<UserDetailResponse>.Forbidden(
                ErrorCodes.CannotModifySelf,
                "You cannot change your own roles. Ask another administrator.");
        }

        var rolesResult = await ResolveRolesAsync(request.Roles, cancellationToken);
        if (!rolesResult.Succeeded)
        {
            return Result<UserDetailResponse>.NotFound(rolesResult.Code!, rolesResult.Message!);
        }

        var targetRoles = rolesResult.Value!;

        // Only guard when the change actually removes the ability to administer roles.
        var keepsAdminAbility = targetRoles.Any(r =>
            r.RolePermissions.Any(rp => rp.Permission is not null && rp.Permission.Name == Permissions.Users.AssignRoles));

        if (!keepsAdminAbility)
        {
            var guard = await EnsureNotLastAdministratorAsync(id, cancellationToken);
            if (!guard.Succeeded)
            {
                return Result<UserDetailResponse>.Forbidden(guard.Code!, guard.Message!);
            }
        }

        var now = _clock.UtcNow;
        var previousRoles = user.UserRoles.Where(ur => ur.Role is not null).Select(ur => ur.Role.Name).OrderBy(n => n).ToArray();

        var targetIds = targetRoles.Select(r => r.Id).ToHashSet();

        foreach (var existing in user.UserRoles.Where(ur => !targetIds.Contains(ur.RoleId)).ToList())
        {
            user.UserRoles.Remove(existing);
        }

        var currentIds = user.UserRoles.Select(ur => ur.RoleId).ToHashSet();
        foreach (var role in targetRoles.Where(r => !currentIds.Contains(r.Id)))
        {
            user.UserRoles.Add(new UserRole
            {
                UserId = user.Id,
                RoleId = role.Id,
                AssignedAtUtc = now,
                AssignedByUserId = _currentUser.UserId
            });
        }

        // Authority changed, so tokens already issued must stop reflecting the old set.
        user.SecurityStamp = Guid.NewGuid();
        user.UpdatedAtUtc = now;

        _audit.Write(new AuditEntry
        {
            EventType = AuditEvents.UserRolesChanged,
            UserId = _currentUser.UserId,
            ActorEmail = _currentUser.Email,
            EntityType = nameof(User),
            EntityId = user.Id.ToString(),
            Details = new Dictionary<string, object?>
            {
                ["from"] = previousRoles,
                ["to"] = targetRoles.Select(r => r.Name).OrderBy(n => n).ToArray()
            }
        });

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return await ReloadDetailAsync(user.Id, cancellationToken);
    }

    // -----------------------------------------------------------------
    // Helpers
    // -----------------------------------------------------------------

    /// <summary>
    /// Refuses a change that would leave no active account able to assign roles. Without
    /// this the estate can be bricked by one careless edit, recoverable only by hand in
    /// the database.
    /// </summary>
    private async Task<Result> EnsureNotLastAdministratorAsync(Guid userId, CancellationToken cancellationToken)
    {
        var remaining = await _users.CountActiveUsersWithPermissionAsync(
            Permissions.Users.AssignRoles,
            userId,
            cancellationToken);

        return remaining > 0
            ? Result.Success()
            : Result.Forbidden(
                ErrorCodes.LastAdministrator,
                "This is the only active account that can manage roles. Grant that ability to another user first.");
    }

    private async Task<Result<IReadOnlyList<Role>>> ResolveRolesAsync(IReadOnlyList<string> roleNames, CancellationToken cancellationToken)
    {
        if (roleNames.Count == 0)
        {
            return Result<IReadOnlyList<Role>>.Success(Array.Empty<Role>());
        }

        var requested = roleNames
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var found = await _roles.FindByNamesAsync(requested, cancellationToken);

        var foundNames = found.Select(r => r.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var missing = requested.Where(name => !foundNames.Contains(name)).ToList();

        if (missing.Count > 0)
        {
            return Result<IReadOnlyList<Role>>.NotFound(
                ErrorCodes.RoleNotFound,
                $"Unknown role(s): {string.Join(", ", missing)}.");
        }

        return Result<IReadOnlyList<Role>>.Success(found);
    }

    private async Task<Result<IReadOnlyList<Site>>> ResolveSitesAsync(IReadOnlyList<Guid> siteIds, Guid? primarySiteId, CancellationToken cancellationToken)
    {
        var ids = siteIds.ToHashSet();
        if (primarySiteId.HasValue)
        {
            // The primary site is always in scope; requiring the client to also list it
            // would be a rule people forget.
            ids.Add(primarySiteId.Value);
        }

        if (ids.Count == 0)
        {
            return Result<IReadOnlyList<Site>>.Success(Array.Empty<Site>());
        }

        var found = await _sites.FindByIdsAsync(ids, cancellationToken);
        if (found.Count != ids.Count)
        {
            var foundIds = found.Select(s => s.Id).ToHashSet();
            var missing = ids.Where(id => !foundIds.Contains(id)).Select(id => id.ToString());
            return Result<IReadOnlyList<Site>>.NotFound(ErrorCodes.SiteNotFound, $"Unknown site(s): {string.Join(", ", missing)}.");
        }

        return Result<IReadOnlyList<Site>>.Success(found);
    }

    private static void ReplaceSites(User user, IReadOnlyList<Site> sites, DateTime now)
    {
        var targetIds = sites.Select(s => s.Id).ToHashSet();

        foreach (var existing in user.UserSites.Where(us => !targetIds.Contains(us.SiteId)).ToList())
        {
            user.UserSites.Remove(existing);
        }

        var currentIds = user.UserSites.Select(us => us.SiteId).ToHashSet();
        foreach (var site in sites.Where(s => !currentIds.Contains(s.Id)))
        {
            user.UserSites.Add(new UserSite { UserId = user.Id, SiteId = site.Id, AssignedAtUtc = now });
        }
    }

    private async Task<Result<UserDetailResponse>> ReloadDetailAsync(Guid id, CancellationToken cancellationToken)
    {
        var detail = await _users.GetDetailAsync(id, cancellationToken);
        return detail is null
            ? Result<UserDetailResponse>.NotFound(ErrorCodes.UserNotFound, "That user does not exist.")
            : Result<UserDetailResponse>.Success(detail);
    }

    private static string Normalize(string value) => value.Trim().ToUpperInvariant();
}
