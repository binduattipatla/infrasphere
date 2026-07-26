using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Users;
using InfraSphere.Domain.Constants;
using InfraSphere.Domain.Entities;
using InfraSphere.Domain.Enums;

namespace InfraSphere.UnitTests.Fakes;

/// <summary>
/// A hand-written in-memory stand-in for the whole persistence layer.
/// </summary>
/// <remarks>
/// Hand-written rather than mocked, and in-memory rather than EF Core's InMemory
/// provider, for two reasons. A mock framework would make these tests assert that
/// particular methods were called, which is a test of the implementation rather than the
/// behaviour. And the InMemory provider still requires the EF Core stack to be wired up
/// for what is, at heart, a test of rules that have nothing to do with a database.
/// <para>
/// The store below is the single source of truth shared by every fake repository, so
/// writing through one and reading through another behaves the way the real thing does.
/// </para>
/// </remarks>
public sealed class FakeStore
{
    public List<Site> Sites { get; } = new();

    public List<User> Users { get; } = new();

    public List<Role> Roles { get; } = new();

    public List<Permission> Permissions { get; } = new();

    public List<RefreshToken> RefreshTokens { get; } = new();

    public List<PasswordResetToken> PasswordResetTokens { get; } = new();

    public List<AuditEntry> AuditEntries { get; } = new();

    public int SaveCount { get; set; }

    /// <summary>
    /// Populates the permission catalogue and system roles exactly as
    /// <c>DatabaseSeeder</c> does, so tests exercise the real role definitions rather
    /// than a simplified stand-in.
    /// </summary>
    public FakeStore SeedCatalogue()
    {
        foreach (var definition in Domain.Constants.Permissions.All)
        {
            Permissions.Add(new Permission
            {
                Id = Guid.NewGuid(),
                Name = definition.Name,
                Module = definition.Module,
                Description = definition.Description,
                CreatedAtUtc = DateTime.UtcNow
            });
        }

        foreach (var definition in SystemRoles.All)
        {
            var role = new Role
            {
                Id = Guid.NewGuid(),
                Name = definition.Name,
                NormalizedName = definition.Name.ToUpperInvariant(),
                Description = definition.Description,
                IsSystemRole = true
            };

            foreach (var permissionName in definition.Permissions)
            {
                var permission = Permissions.First(p => p.Name == permissionName);
                role.RolePermissions.Add(new RolePermission
                {
                    RoleId = role.Id,
                    Role = role,
                    PermissionId = permission.Id,
                    Permission = permission
                });
            }

            Roles.Add(role);
        }

        return this;
    }

    /// <summary>
    /// Populates navigation properties from the foreign keys, the way EF Core's
    /// relationship fix-up does on save.
    /// </summary>
    /// <remarks>
    /// Services legitimately create a join row by id alone —
    /// <c>new UserRole { UserId = …, RoleId = … }</c> — and rely on EF to attach the
    /// related entity. Without this, the fake would hand back join rows whose <c>Role</c>
    /// is null and the tests would fail on a difference between the fake and the real
    /// provider rather than on anything the service did wrong.
    /// </remarks>
    public void FixUpNavigations()
    {
        foreach (var user in Users)
        {
            foreach (var userRole in user.UserRoles)
            {
                userRole.User ??= user;
                userRole.Role ??= Roles.First(r => r.Id == userRole.RoleId);
            }

            foreach (var userSite in user.UserSites)
            {
                userSite.User ??= user;
                userSite.Site ??= Sites.First(s => s.Id == userSite.SiteId);
            }
        }

        foreach (var role in Roles)
        {
            foreach (var rolePermission in role.RolePermissions)
            {
                rolePermission.Role ??= role;
                rolePermission.Permission ??= Permissions.First(p => p.Id == rolePermission.PermissionId);
            }
        }
    }

    /// <summary>Adds a user with the given roles, wiring both sides of the navigation properties.</summary>
    public User AddUser(string email, string passwordHash, params string[] roleNames)
    {
        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            EmailConfirmed = true,
            PasswordHash = passwordHash,
            FirstName = "Test",
            LastName = "User",
            Status = UserStatus.Active,
            CreatedAtUtc = DateTime.UtcNow
        };

        foreach (var roleName in roleNames)
        {
            var role = Roles.First(r => r.Name == roleName);
            user.UserRoles.Add(new UserRole { UserId = user.Id, User = user, RoleId = role.Id, Role = role });
        }

        Users.Add(user);
        return user;
    }
}

/// <summary>A clock the test drives by hand, so lockouts and expiry need no real waiting.</summary>
public sealed class FakeClock : IDateTimeProvider
{
    public FakeClock(DateTime? start = null) =>
        UtcNow = start ?? new DateTime(2026, 1, 1, 9, 0, 0, DateTimeKind.Utc);

    public DateTime UtcNow { get; set; }

    public void Advance(TimeSpan by) => UtcNow = UtcNow.Add(by);
}

public sealed class FakeUnitOfWork : IUnitOfWork
{
    private readonly FakeStore _store;

    public FakeUnitOfWork(FakeStore store) => _store = store;

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        _store.SaveCount++;
        _store.FixUpNavigations();
        return Task.FromResult(1);
    }

    public Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken = default)
        => operation(cancellationToken);
}

public sealed class FakeUserRepository : IUserRepository
{
    private readonly FakeStore _store;

    public FakeUserRepository(FakeStore store) => _store = store;

    public Task<User?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Users.FirstOrDefault(u => u.Id == id));

    public Task<User?> FindByIdWithAuthorizationAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Users.FirstOrDefault(u => u.Id == id));

    public Task<User?> FindByNormalizedEmailAsync(string normalizedEmail, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Users.FirstOrDefault(u => u.NormalizedEmail == normalizedEmail));

    public Task<User?> FindByNormalizedEmailWithAuthorizationAsync(string normalizedEmail, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Users.FirstOrDefault(u => u.NormalizedEmail == normalizedEmail));

    public Task<bool> EmailExistsAsync(string normalizedEmail, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Users.Any(u => u.NormalizedEmail == normalizedEmail));

    public Task<bool> EmployeeNumberExistsAsync(string employeeNumber, Guid? excludingUserId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Users.Any(u => u.EmployeeNumber == employeeNumber && u.Id != excludingUserId));

    public Task<PagedResult<UserSummaryResponse>> SearchAsync(UserSearchQuery query, CancellationToken cancellationToken = default)
    {
        var items = _store.Users
            .Select(u => new UserSummaryResponse
            {
                Id = u.Id,
                Email = u.Email,
                FullName = u.FullName,
                Status = u.Status.ToString(),
                CreatedAtUtc = u.CreatedAtUtc,
                Roles = u.UserRoles.Select(ur => ur.Role.Name).ToList()
            })
            .ToList();

        return Task.FromResult(new PagedResult<UserSummaryResponse>(items, items.Count, query.Page, query.PageSize));
    }

    public Task<UserDetailResponse?> GetDetailAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var user = _store.Users.FirstOrDefault(u => u.Id == id);
        if (user is null)
        {
            return Task.FromResult<UserDetailResponse?>(null);
        }

        return Task.FromResult<UserDetailResponse?>(new UserDetailResponse
        {
            Id = user.Id,
            Email = user.Email,
            FirstName = user.FirstName,
            LastName = user.LastName,
            FullName = user.FullName,
            Status = user.Status.ToString(),
            EmailConfirmed = user.EmailConfirmed,
            CreatedAtUtc = user.CreatedAtUtc,
            Roles = user.UserRoles.Select(ur => ur.Role.Name).OrderBy(n => n).ToList(),
            Permissions = user.UserRoles
                .SelectMany(ur => ur.Role.RolePermissions)
                .Select(rp => rp.Permission.Name)
                .Distinct()
                .OrderBy(n => n)
                .ToList()
        });
    }

    public Task<IReadOnlyList<string>> GetEffectivePermissionsAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = _store.Users.FirstOrDefault(u => u.Id == userId);
        IReadOnlyList<string> permissions = user is null
            ? Array.Empty<string>()
            : user.UserRoles.SelectMany(ur => ur.Role.RolePermissions).Select(rp => rp.Permission.Name).Distinct().ToList();

        return Task.FromResult(permissions);
    }

    public Task<int> CountActiveUsersWithPermissionAsync(string permissionName, Guid? excludingUserId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Users.Count(u =>
            u.Status == UserStatus.Active &&
            u.Id != excludingUserId &&
            u.UserRoles.Any(ur => ur.Role.RolePermissions.Any(rp => rp.Permission.Name == permissionName))));

    public Task<int> CountActiveUsersWithPermissionOutsideRoleAsync(string permissionName, Guid excludingRoleId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Users.Count(u =>
            u.Status == UserStatus.Active &&
            u.UserRoles.Any(ur =>
                ur.RoleId != excludingRoleId &&
                ur.Role.RolePermissions.Any(rp => rp.Permission.Name == permissionName))));

    public Task<User?> FindByIdWithSitesAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Users.FirstOrDefault(u => u.Id == id));

    public void Add(User user) => _store.Users.Add(user);

    public void Remove(User user) => _store.Users.Remove(user);
}

public sealed class FakeRoleRepository : IRoleRepository
{
    private readonly FakeStore _store;

    public FakeRoleRepository(FakeStore store) => _store = store;

    public Task<Role?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Roles.FirstOrDefault(r => r.Id == id));

    public Task<Role?> FindByIdWithPermissionsAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Roles.FirstOrDefault(r => r.Id == id));

    public Task<Role?> FindByNormalizedNameAsync(string normalizedName, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Roles.FirstOrDefault(r => r.NormalizedName == normalizedName));

    public Task<IReadOnlyList<Role>> FindByNamesAsync(IEnumerable<string> names, CancellationToken cancellationToken = default)
    {
        var wanted = names.Select(n => n.Trim().ToUpperInvariant()).ToHashSet();
        IReadOnlyList<Role> found = _store.Roles.Where(r => wanted.Contains(r.NormalizedName)).ToList();
        return Task.FromResult(found);
    }

    public Task<IReadOnlyList<Role>> ListAllAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Role>>(_store.Roles.ToList());

    public Task<bool> NameExistsAsync(string normalizedName, Guid? excludingRoleId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Roles.Any(r => r.NormalizedName == normalizedName && r.Id != excludingRoleId));

    public Task<int> CountUsersAsync(Guid roleId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Users.Count(u => u.UserRoles.Any(ur => ur.RoleId == roleId)));

    public Task<IReadOnlyDictionary<Guid, int>> CountUsersByRoleAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyDictionary<Guid, int> counts = _store.Users
            .SelectMany(u => u.UserRoles)
            .GroupBy(ur => ur.RoleId)
            .ToDictionary(g => g.Key, g => g.Count());

        return Task.FromResult(counts);
    }

    public void Add(Role role) => _store.Roles.Add(role);

    public void Remove(Role role) => _store.Roles.Remove(role);
}

public sealed class FakePermissionRepository : IPermissionRepository
{
    private readonly FakeStore _store;

    public FakePermissionRepository(FakeStore store) => _store = store;

    public Task<IReadOnlyList<Permission>> ListAllAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Permission>>(_store.Permissions.ToList());

    public Task<IReadOnlyList<Permission>> FindByNamesAsync(IEnumerable<string> names, CancellationToken cancellationToken = default)
    {
        var wanted = names.ToHashSet(StringComparer.Ordinal);
        IReadOnlyList<Permission> found = _store.Permissions.Where(p => wanted.Contains(p.Name)).ToList();
        return Task.FromResult(found);
    }
}

public sealed class FakeSiteRepository : ISiteRepository
{
    private readonly FakeStore _store;

    public FakeSiteRepository(FakeStore store) => _store = store;

    public Task<Site?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Sites.FirstOrDefault(s => s.Id == id));

    public Task<IReadOnlyList<Site>> FindByIdsAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default)
    {
        var wanted = ids.ToHashSet();
        IReadOnlyList<Site> found = _store.Sites.Where(s => wanted.Contains(s.Id)).ToList();
        return Task.FromResult(found);
    }

    public Task<IReadOnlyList<Site>> ListActiveAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Site>>(_store.Sites.Where(s => s.IsActive).ToList());

    public Task<IReadOnlyList<Site>> ListAllAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Site>>(_store.Sites.OrderBy(s => s.Code).ToList());

    public Task<IReadOnlyList<Guid>> ListSiteIdsForUserAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = _store.Users.FirstOrDefault(candidate => candidate.Id == userId);
        var siteIds = user?.UserSites.Select(userSite => userSite.SiteId).ToHashSet() ?? new HashSet<Guid>();
        if (user?.PrimarySiteId is Guid primarySiteId)
        {
            siteIds.Add(primarySiteId);
        }

        return Task.FromResult<IReadOnlyList<Guid>>(siteIds.ToList());
    }

    public Task<bool> CodeExistsAsync(string code, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.Sites.Any(site => site.Code == code));

    public void Add(Site site) => _store.Sites.Add(site);
}

public sealed class FakeRefreshTokenRepository : IRefreshTokenRepository
{
    private readonly FakeStore _store;

    public FakeRefreshTokenRepository(FakeStore store) => _store = store;

    public Task<RefreshToken?> FindByHashAsync(string tokenHash, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.RefreshTokens.FirstOrDefault(t => t.TokenHash == tokenHash));

    public Task<IReadOnlyList<RefreshToken>> ListActiveForUserAsync(Guid userId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<RefreshToken>>(
            _store.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAtUtc == null).ToList());

    public void Add(RefreshToken token) => _store.RefreshTokens.Add(token);

    public Task<int> DeleteExpiredAsync(DateTime olderThanUtc, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.RefreshTokens.RemoveAll(t => t.ExpiresAtUtc < olderThanUtc));
}

public sealed class FakePasswordResetTokenRepository : IPasswordResetTokenRepository
{
    private readonly FakeStore _store;

    public FakePasswordResetTokenRepository(FakeStore store) => _store = store;

    public Task<PasswordResetToken?> FindByHashAsync(string tokenHash, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.PasswordResetTokens.FirstOrDefault(t => t.TokenHash == tokenHash));

    public Task InvalidateOutstandingAsync(Guid userId, DateTime utcNow, CancellationToken cancellationToken = default)
    {
        foreach (var token in _store.PasswordResetTokens.Where(t => t.UserId == userId && t.ConsumedAtUtc == null))
        {
            token.ConsumedAtUtc = utcNow;
        }

        return Task.CompletedTask;
    }

    public void Add(PasswordResetToken token) => _store.PasswordResetTokens.Add(token);
}

/// <summary>Records audit entries in the store so tests can assert on what was logged.</summary>
public sealed class FakeAuditLogger : IAuditLogger
{
    private readonly FakeStore _store;

    public FakeAuditLogger(FakeStore store) => _store = store;

    public void Write(AuditEntry entry) => _store.AuditEntries.Add(entry);

    public Task WriteImmediatelyAsync(AuditEntry entry, CancellationToken cancellationToken = default)
    {
        _store.AuditEntries.Add(entry);
        return Task.CompletedTask;
    }
}

/// <summary>Captures the most recent reset link instead of sending mail.</summary>
public sealed class FakeEmailSender : IEmailSender
{
    public string? LastResetUrl { get; private set; }

    public string? LastResetRecipient { get; private set; }

    public int PasswordChangedNotices { get; private set; }

    public int WelcomeMessages { get; private set; }

    public Task SendPasswordResetAsync(string toEmail, string displayName, string resetUrl, TimeSpan validFor, CancellationToken cancellationToken = default)
    {
        LastResetRecipient = toEmail;
        LastResetUrl = resetUrl;
        return Task.CompletedTask;
    }

    public Task SendWelcomeAsync(string toEmail, string displayName, CancellationToken cancellationToken = default)
    {
        WelcomeMessages++;
        return Task.CompletedTask;
    }

    public Task SendPasswordChangedNoticeAsync(string toEmail, string displayName, CancellationToken cancellationToken = default)
    {
        PasswordChangedNotices++;
        return Task.CompletedTask;
    }
}

/// <summary>
/// Issues a deterministic, unsigned stand-in for a JWT.
/// </summary>
/// <remarks>
/// The real signing is <c>JwtAccessTokenService</c>'s job and is tested separately. What
/// these tests care about is which claims <c>AuthService</c> puts into a token, so the
/// descriptor is captured verbatim and the token value itself is just a counter.
/// </remarks>
public sealed class FakeAccessTokenService : IAccessTokenService
{
    private int _counter;

    public List<AccessTokenDescriptor> Issued { get; } = new();

    public TimeSpan Lifetime { get; set; } = TimeSpan.FromMinutes(15);

    public IDateTimeProvider Clock { get; set; } = new FakeClock();

    public AccessToken Create(AccessTokenDescriptor descriptor)
    {
        Issued.Add(descriptor);
        _counter++;
        return new AccessToken($"access-token-{_counter}", Clock.UtcNow.Add(Lifetime), Guid.NewGuid().ToString("N"));
    }
}

/// <summary>
/// Produces predictable token values so a test can assert on rotation without having to
/// capture random strings.
/// </summary>
public sealed class FakeSecureTokenGenerator : ISecureTokenGenerator
{
    private int _counter;

    public string CreateToken() => $"refresh-token-{++_counter}";

    public string Hash(string token) => $"sha256({token})";
}

public sealed class FakeCurrentUser : ICurrentUser
{
    public Guid? UserId { get; set; }

    public string? Email { get; set; }

    public bool IsAuthenticated => UserId.HasValue;

    public IReadOnlyCollection<string> Permissions { get; set; } = Array.Empty<string>();

    public IReadOnlyCollection<string> Roles { get; set; } = Array.Empty<string>();

    public bool HasPermission(string permission) => Permissions.Contains(permission);
}

public sealed class FakeRequestContext : IRequestContext
{
    public string? IpAddress { get; set; } = "203.0.113.10";

    public string? UserAgent { get; set; } = "InfraSphere.Tests";
}
