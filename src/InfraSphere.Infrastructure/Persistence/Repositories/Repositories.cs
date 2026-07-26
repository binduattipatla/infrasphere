using InfraSphere.Application.Abstractions;
using InfraSphere.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace InfraSphere.Infrastructure.Persistence.Repositories;

public sealed class RoleRepository : IRoleRepository
{
    private readonly InfraSphereDbContext _db;

    public RoleRepository(InfraSphereDbContext db) => _db = db;

    public Task<Role?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        _db.Roles.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public Task<Role?> FindByIdWithPermissionsAsync(Guid id, CancellationToken cancellationToken = default) =>
        _db.Roles
            .Include(r => r.RolePermissions)
                .ThenInclude(rp => rp.Permission)
            .FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public Task<Role?> FindByNormalizedNameAsync(string normalizedName, CancellationToken cancellationToken = default) =>
        _db.Roles.FirstOrDefaultAsync(r => r.NormalizedName == normalizedName, cancellationToken);

    /// <summary>
    /// Looks roles up by display name, case-insensitively, with permissions loaded —
    /// <c>UserService.AssignRolesAsync</c> inspects them to decide whether the change
    /// would remove the last administrator.
    /// </summary>
    public async Task<IReadOnlyList<Role>> FindByNamesAsync(IEnumerable<string> names, CancellationToken cancellationToken = default)
    {
        var normalized = names
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name.Trim().ToUpperInvariant())
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (normalized.Count == 0)
        {
            return Array.Empty<Role>();
        }

        return await _db.Roles
            .Include(r => r.RolePermissions)
                .ThenInclude(rp => rp.Permission)
            .Where(r => normalized.Contains(r.NormalizedName))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Role>> ListAllAsync(CancellationToken cancellationToken = default) =>
        await _db.Roles
            .AsNoTracking()
            .Include(r => r.RolePermissions)
                .ThenInclude(rp => rp.Permission)
            .OrderBy(r => r.Name)
            .ToListAsync(cancellationToken);

    public Task<bool> NameExistsAsync(string normalizedName, Guid? excludingRoleId, CancellationToken cancellationToken = default) =>
        _db.Roles.AnyAsync(
            r => r.NormalizedName == normalizedName && (excludingRoleId == null || r.Id != excludingRoleId.Value),
            cancellationToken);

    public Task<int> CountUsersAsync(Guid roleId, CancellationToken cancellationToken = default) =>
        _db.UserRoles.CountAsync(ur => ur.RoleId == roleId, cancellationToken);

    /// <summary>
    /// One grouped query for the whole role list, so rendering N roles does not issue N
    /// count queries.
    /// </summary>
    public async Task<IReadOnlyDictionary<Guid, int>> CountUsersByRoleAsync(CancellationToken cancellationToken = default)
    {
        var counts = await _db.UserRoles
            .AsNoTracking()
            .GroupBy(ur => ur.RoleId)
            .Select(g => new { RoleId = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        return counts.ToDictionary(c => c.RoleId, c => c.Count);
    }

    public void Add(Role role) => _db.Roles.Add(role);

    public void Remove(Role role) => _db.Roles.Remove(role);
}

public sealed class PermissionRepository : IPermissionRepository
{
    private readonly InfraSphereDbContext _db;

    public PermissionRepository(InfraSphereDbContext db) => _db = db;

    public async Task<IReadOnlyList<Permission>> ListAllAsync(CancellationToken cancellationToken = default) =>
        await _db.Permissions
            .AsNoTracking()
            .OrderBy(p => p.Module)
            .ThenBy(p => p.Name)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Permission>> FindByNamesAsync(IEnumerable<string> names, CancellationToken cancellationToken = default)
    {
        var wanted = names
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (wanted.Count == 0)
        {
            return Array.Empty<Permission>();
        }

        return await _db.Permissions
            .Where(p => wanted.Contains(p.Name))
            .ToListAsync(cancellationToken);
    }
}

public sealed class SiteRepository : ISiteRepository
{
    private readonly InfraSphereDbContext _db;

    public SiteRepository(InfraSphereDbContext db) => _db = db;

    public Task<Site?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        _db.Sites.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Site>> FindByIdsAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default)
    {
        var wanted = ids.Distinct().ToList();
        if (wanted.Count == 0)
        {
            return Array.Empty<Site>();
        }

        return await _db.Sites.Where(s => wanted.Contains(s.Id)).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Site>> ListActiveAsync(CancellationToken cancellationToken = default) =>
        await _db.Sites
            .AsNoTracking()
            .Where(s => s.IsActive)
            .OrderBy(s => s.Code)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Site>> ListAllAsync(CancellationToken cancellationToken = default) =>
        await _db.Sites
            .AsNoTracking()
            .OrderBy(s => s.Code)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListSiteIdsForUserAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var primarySiteIds = _db.Users
            .Where(user => user.Id == userId && user.PrimarySiteId.HasValue)
            .Select(user => user.PrimarySiteId!.Value);
        var assignedSiteIds = _db.UserSites
            .Where(userSite => userSite.UserId == userId)
            .Select(userSite => userSite.SiteId);

        return await primarySiteIds
            .Union(assignedSiteIds)
            .ToListAsync(cancellationToken);
    }

    public Task<bool> CodeExistsAsync(string code, CancellationToken cancellationToken = default) =>
        _db.Sites.AnyAsync(site => site.Code == code, cancellationToken);

    public void Add(Site site) => _db.Sites.Add(site);
}

public sealed class RefreshTokenRepository : IRefreshTokenRepository
{
    private readonly InfraSphereDbContext _db;

    public RefreshTokenRepository(InfraSphereDbContext db) => _db = db;

    public Task<RefreshToken?> FindByHashAsync(string tokenHash, CancellationToken cancellationToken = default) =>
        _db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);

    public async Task<IReadOnlyList<RefreshToken>> ListActiveForUserAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        // Expiry is filtered in the caller's clock rather than the database's, so tests
        // that move time forward behave the same as production. The database filter here
        // is only on revocation, which is a stored fact.
        return await _db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAtUtc == null)
            .ToListAsync(cancellationToken);
    }

    public void Add(RefreshToken token) => _db.RefreshTokens.Add(token);

    public Task<int> DeleteExpiredAsync(DateTime olderThanUtc, CancellationToken cancellationToken = default) =>
        _db.RefreshTokens
            .Where(t => t.ExpiresAtUtc < olderThanUtc)
            .ExecuteDeleteAsync(cancellationToken);
}

public sealed class PasswordResetTokenRepository : IPasswordResetTokenRepository
{
    private readonly InfraSphereDbContext _db;

    public PasswordResetTokenRepository(InfraSphereDbContext db) => _db = db;

    public Task<PasswordResetToken?> FindByHashAsync(string tokenHash, CancellationToken cancellationToken = default) =>
        _db.PasswordResetTokens.FirstOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);

    /// <summary>
    /// Marks any outstanding reset tokens as consumed so that requesting a new link
    /// retires the previous one. Loaded and mutated rather than bulk-updated, so the
    /// change joins the caller's unit of work instead of committing on its own.
    /// </summary>
    public async Task InvalidateOutstandingAsync(Guid userId, DateTime utcNow, CancellationToken cancellationToken = default)
    {
        var outstanding = await _db.PasswordResetTokens
            .Where(t => t.UserId == userId && t.ConsumedAtUtc == null)
            .ToListAsync(cancellationToken);

        foreach (var token in outstanding)
        {
            token.ConsumedAtUtc = utcNow;
        }
    }

    public void Add(PasswordResetToken token) => _db.PasswordResetTokens.Add(token);
}

/// <summary>
/// Commits the change tracker. One <see cref="InfraSphereDbContext"/> is shared by every
/// repository in a request (they are all scoped), which is what makes a single
/// <see cref="SaveChangesAsync"/> atomic across them.
/// </summary>
public sealed class UnitOfWork : IUnitOfWork
{
    private readonly InfraSphereDbContext _db;

    public UnitOfWork(InfraSphereDbContext db) => _db = db;

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
        _db.SaveChangesAsync(cancellationToken);

    public async Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken = default)
    {
        // Joining an ambient transaction rather than starting a nested one, which
        // PostgreSQL does not support: if a caller further up already opened one, that
        // transaction owns the commit.
        if (_db.Database.CurrentTransaction is not null)
        {
            return await operation(cancellationToken);
        }

        await using IDbContextTransaction transaction = await _db.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var result = await operation(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }
}
