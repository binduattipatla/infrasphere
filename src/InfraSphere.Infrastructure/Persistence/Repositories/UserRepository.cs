using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Users;
using InfraSphere.Domain.Entities;
using InfraSphere.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace InfraSphere.Infrastructure.Persistence.Repositories;

/// <summary>
/// EF Core implementation of <see cref="IUserRepository"/>.
/// </summary>
/// <remarks>
/// Read paths that feed a response project straight into DTOs, so the database returns
/// only the columns the response needs and no entities are tracked. Write paths load
/// tracked entities, because the service is about to mutate them.
/// </remarks>
public sealed class UserRepository : IUserRepository
{
    private readonly InfraSphereDbContext _db;

    public UserRepository(InfraSphereDbContext db) => _db = db;

    public Task<User?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        _db.Users.FirstOrDefaultAsync(u => u.Id == id, cancellationToken);

    public Task<User?> FindByIdWithAuthorizationAsync(Guid id, CancellationToken cancellationToken = default) =>
        AuthorizationQuery().FirstOrDefaultAsync(u => u.Id == id, cancellationToken);

    public Task<User?> FindByIdWithSitesAsync(Guid id, CancellationToken cancellationToken = default) =>
        _db.Users
            .Include(u => u.UserSites)
            .FirstOrDefaultAsync(u => u.Id == id, cancellationToken);

    public Task<User?> FindByNormalizedEmailAsync(string normalizedEmail, CancellationToken cancellationToken = default) =>
        _db.Users.FirstOrDefaultAsync(u => u.NormalizedEmail == normalizedEmail, cancellationToken);

    public Task<User?> FindByNormalizedEmailWithAuthorizationAsync(string normalizedEmail, CancellationToken cancellationToken = default) =>
        AuthorizationQuery().FirstOrDefaultAsync(u => u.NormalizedEmail == normalizedEmail, cancellationToken);

    public Task<bool> EmailExistsAsync(string normalizedEmail, CancellationToken cancellationToken = default) =>
        _db.Users.AnyAsync(u => u.NormalizedEmail == normalizedEmail, cancellationToken);

    public Task<bool> EmployeeNumberExistsAsync(string employeeNumber, Guid? excludingUserId, CancellationToken cancellationToken = default) =>
        _db.Users.AnyAsync(
            u => u.EmployeeNumber == employeeNumber && (excludingUserId == null || u.Id != excludingUserId.Value),
            cancellationToken);

    public async Task<PagedResult<UserSummaryResponse>> SearchAsync(UserSearchQuery query, CancellationToken cancellationToken = default)
    {
        var page = query.Page < 1 ? 1 : query.Page;
        var pageSize = query.PageSize is < 1 or > 200 ? 25 : query.PageSize;

        IQueryable<User> source = _db.Users.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = $"%{query.Search.Trim()}%";

            // EF.Functions.ILike maps to PostgreSQL's case-insensitive LIKE, which keeps
            // the match in the database instead of pulling rows back to filter in memory.
            source = source.Where(u =>
                EF.Functions.ILike(u.FirstName, term) ||
                EF.Functions.ILike(u.LastName, term) ||
                EF.Functions.ILike(u.Email, term) ||
                (u.EmployeeNumber != null && EF.Functions.ILike(u.EmployeeNumber, term)));
        }

        if (query.Status.HasValue)
        {
            source = source.Where(u => u.Status == query.Status.Value);
        }

        if (query.SiteId.HasValue)
        {
            var siteId = query.SiteId.Value;
            source = source.Where(u => u.PrimarySiteId == siteId || u.UserSites.Any(us => us.SiteId == siteId));
        }

        if (!string.IsNullOrWhiteSpace(query.Role))
        {
            var roleName = query.Role.Trim();
            source = source.Where(u => u.UserRoles.Any(ur => ur.Role.Name == roleName));
        }

        var totalCount = await source.CountAsync(cancellationToken);
        if (totalCount == 0)
        {
            return PagedResult<UserSummaryResponse>.Empty(page, pageSize);
        }

        source = ApplySort(source, query.SortBy, query.SortDescending);

        var items = await source
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(u => new UserSummaryResponse
            {
                Id = u.Id,
                Email = u.Email,
                FullName = u.FirstName + " " + u.LastName,
                JobTitle = u.JobTitle,
                EmployeeNumber = u.EmployeeNumber,
                Status = u.Status.ToString(),
                PrimarySiteName = u.PrimarySite != null ? u.PrimarySite.Name : null,
                LastLoginAtUtc = u.LastLoginAtUtc,
                CreatedAtUtc = u.CreatedAtUtc,
                Roles = u.UserRoles.Select(ur => ur.Role.Name).ToList()
            })
            .ToListAsync(cancellationToken);

        return new PagedResult<UserSummaryResponse>(items, totalCount, page, pageSize);
    }

    public async Task<UserDetailResponse?> GetDetailAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _db.Users
            .AsNoTracking()
            .Where(u => u.Id == id)
            .Select(u => new UserDetailResponse
            {
                Id = u.Id,
                Email = u.Email,
                EmailConfirmed = u.EmailConfirmed,
                FirstName = u.FirstName,
                LastName = u.LastName,
                FullName = u.FirstName + " " + u.LastName,
                PhoneNumber = u.PhoneNumber,
                JobTitle = u.JobTitle,
                EmployeeNumber = u.EmployeeNumber,
                PrimarySiteId = u.PrimarySiteId,
                PrimarySiteName = u.PrimarySite != null ? u.PrimarySite.Name : null,
                Status = u.Status.ToString(),
                LastLoginAtUtc = u.LastLoginAtUtc,
                LockoutEndUtc = u.LockoutEndUtc,
                AccessFailedCount = u.AccessFailedCount,
                CreatedAtUtc = u.CreatedAtUtc,
                UpdatedAtUtc = u.UpdatedAtUtc,
                Roles = u.UserRoles
                    .Select(ur => ur.Role.Name)
                    .OrderBy(name => name)
                    .ToList(),
                Permissions = u.UserRoles
                    .SelectMany(ur => ur.Role.RolePermissions)
                    .Select(rp => rp.Permission.Name)
                    .Distinct()
                    .OrderBy(name => name)
                    .ToList(),
                // Order on the mapped column, not on the projected property: the sort has
                // to be something the database can express.
                Sites = u.UserSites
                    .OrderBy(us => us.Site.Code)
                    .Select(us => new SiteSummaryResponse
                    {
                        Id = us.Site.Id,
                        Code = us.Site.Code,
                        Name = us.Site.Name
                    })
                    .ToList()
            })
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<string>> GetEffectivePermissionsAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        return await _db.UserRoles
            .AsNoTracking()
            .Where(ur => ur.UserId == userId)
            .SelectMany(ur => ur.Role.RolePermissions)
            .Select(rp => rp.Permission.Name)
            .Distinct()
            .OrderBy(name => name)
            .ToListAsync(cancellationToken);
    }

    public Task<int> CountActiveUsersWithPermissionAsync(string permissionName, Guid? excludingUserId, CancellationToken cancellationToken = default) =>
        _db.Users
            .AsNoTracking()
            .Where(u => u.Status == UserStatus.Active)
            .Where(u => excludingUserId == null || u.Id != excludingUserId.Value)
            .Where(u => u.UserRoles.Any(ur => ur.Role.RolePermissions.Any(rp => rp.Permission.Name == permissionName)))
            .CountAsync(cancellationToken);

    public Task<int> CountActiveUsersWithPermissionOutsideRoleAsync(string permissionName, Guid excludingRoleId, CancellationToken cancellationToken = default) =>
        _db.Users
            .AsNoTracking()
            .Where(u => u.Status == UserStatus.Active)
            .Where(u => u.UserRoles.Any(ur =>
                ur.RoleId != excludingRoleId &&
                ur.Role.RolePermissions.Any(rp => rp.Permission.Name == permissionName)))
            .CountAsync(cancellationToken);

    public void Add(User user) => _db.Users.Add(user);

    public void Remove(User user) => _db.Users.Remove(user);

    /// <summary>
    /// Loads the graph the token issuer needs: the user, their roles, and each role's
    /// permissions. Split into a separate query because a single join across three
    /// collections multiplies rows badly.
    /// </summary>
    private IQueryable<User> AuthorizationQuery() =>
        _db.Users
            .Include(u => u.PrimarySite)
            .Include(u => u.UserRoles)
                .ThenInclude(ur => ur.Role)
                    .ThenInclude(r => r.RolePermissions)
                        .ThenInclude(rp => rp.Permission)
            .AsSplitQuery();

    private static IQueryable<User> ApplySort(IQueryable<User> source, string? sortBy, bool descending) =>
        (sortBy?.Trim().ToLowerInvariant()) switch
        {
            "createdat" => descending
                ? source.OrderByDescending(u => u.CreatedAtUtc)
                : source.OrderBy(u => u.CreatedAtUtc),

            "email" => descending
                ? source.OrderByDescending(u => u.Email)
                : source.OrderBy(u => u.Email),

            // Users who have never signed in sort last either way, which is more useful
            // than having a block of nulls at the top.
            "lastlogin" => descending
                ? source.OrderByDescending(u => u.LastLoginAtUtc == null).ThenByDescending(u => u.LastLoginAtUtc)
                : source.OrderBy(u => u.LastLoginAtUtc == null).ThenBy(u => u.LastLoginAtUtc),

            _ => descending
                ? source.OrderByDescending(u => u.LastName).ThenByDescending(u => u.FirstName).ThenByDescending(u => u.Id)
                : source.OrderBy(u => u.LastName).ThenBy(u => u.FirstName).ThenBy(u => u.Id)
        };
}
