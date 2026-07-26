using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Users;
using InfraSphere.Domain.Entities;

namespace InfraSphere.Application.Abstractions;

/// <summary>
/// Commits the work accumulated by the repositories in one transaction.
/// </summary>
/// <remarks>
/// Repositories stage changes; only this type writes them. That is what lets a single
/// service method create a user, assign their roles and append the audit entry as one
/// atomic unit — a half-created account with no roles is not a state the system can reach.
/// </remarks>
public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs <paramref name="operation"/> inside an explicit database transaction, for the
    /// cases that need more than one <see cref="SaveChangesAsync"/> call to be atomic —
    /// redeeming a reset token while writing the new password hash, for example.
    /// </summary>
    Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken = default);
}

public interface IUserRepository
{
    Task<User?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Loads the user together with roles and role permissions, for token issuing.</summary>
    Task<User?> FindByIdWithAuthorizationAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads the user together with their site assignments, tracked, for an edit that
    /// replaces the site scope.
    /// </summary>
    Task<User?> FindByIdWithSitesAsync(Guid id, CancellationToken cancellationToken = default);

    Task<User?> FindByNormalizedEmailAsync(string normalizedEmail, CancellationToken cancellationToken = default);

    Task<User?> FindByNormalizedEmailWithAuthorizationAsync(string normalizedEmail, CancellationToken cancellationToken = default);

    Task<bool> EmailExistsAsync(string normalizedEmail, CancellationToken cancellationToken = default);

    Task<bool> EmployeeNumberExistsAsync(string employeeNumber, Guid? excludingUserId, CancellationToken cancellationToken = default);

    Task<PagedResult<UserSummaryResponse>> SearchAsync(UserSearchQuery query, CancellationToken cancellationToken = default);

    Task<UserDetailResponse?> GetDetailAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Union of the permission names granted by every role the user holds.</summary>
    Task<IReadOnlyList<string>> GetEffectivePermissionsAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// How many active users hold the given permission. Used to refuse the change that
    /// would leave the estate with no one able to administer it.
    /// </summary>
    Task<int> CountActiveUsersWithPermissionAsync(string permissionName, Guid? excludingUserId, CancellationToken cancellationToken = default);

    /// <summary>
    /// How many active users hold the given permission through some role other than
    /// <paramref name="excludingRoleId"/>. Used to refuse re-permissioning a role when that
    /// would leave nobody holding the permission.
    /// </summary>
    Task<int> CountActiveUsersWithPermissionOutsideRoleAsync(string permissionName, Guid excludingRoleId, CancellationToken cancellationToken = default);

    void Add(User user);

    void Remove(User user);
}

public interface IRoleRepository
{
    Task<Role?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<Role?> FindByIdWithPermissionsAsync(Guid id, CancellationToken cancellationToken = default);

    Task<Role?> FindByNormalizedNameAsync(string normalizedName, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Role>> FindByNamesAsync(IEnumerable<string> names, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Role>> ListAllAsync(CancellationToken cancellationToken = default);

    Task<bool> NameExistsAsync(string normalizedName, Guid? excludingRoleId, CancellationToken cancellationToken = default);

    Task<int> CountUsersAsync(Guid roleId, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<Guid, int>> CountUsersByRoleAsync(CancellationToken cancellationToken = default);

    void Add(Role role);

    void Remove(Role role);
}

public interface IPermissionRepository
{
    Task<IReadOnlyList<Permission>> ListAllAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Permission>> FindByNamesAsync(IEnumerable<string> names, CancellationToken cancellationToken = default);
}

public interface ISiteRepository
{
    Task<Site?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Site>> FindByIdsAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Site>> ListActiveAsync(CancellationToken cancellationToken = default);

    /// <summary>Every site, active or not, ordered by code. Sites number in the tens, so this is not paged.</summary>
    Task<IReadOnlyList<Site>> ListAllAsync(CancellationToken cancellationToken = default);

    /// <summary>The user's primary site plus every site assigned through <c>user_sites</c>.</summary>
    Task<IReadOnlyList<Guid>> ListSiteIdsForUserAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<bool> CodeExistsAsync(string code, CancellationToken cancellationToken = default);

    void Add(Site site);
}

public interface IRefreshTokenRepository
{
    Task<RefreshToken?> FindByHashAsync(string tokenHash, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RefreshToken>> ListActiveForUserAsync(Guid userId, CancellationToken cancellationToken = default);

    void Add(RefreshToken token);

    /// <summary>Housekeeping: drops tokens that expired long enough ago to be useless as evidence.</summary>
    Task<int> DeleteExpiredAsync(DateTime olderThanUtc, CancellationToken cancellationToken = default);
}

public interface IPasswordResetTokenRepository
{
    Task<PasswordResetToken?> FindByHashAsync(string tokenHash, CancellationToken cancellationToken = default);

    /// <summary>
    /// Invalidates any outstanding reset tokens for the user, so requesting a new link
    /// silently retires the previous one.
    /// </summary>
    Task InvalidateOutstandingAsync(Guid userId, DateTime utcNow, CancellationToken cancellationToken = default);

    void Add(PasswordResetToken token);
}
