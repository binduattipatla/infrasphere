using InfraSphere.Application.Common;
using InfraSphere.Application.Services;
using InfraSphere.Domain.Entities;
using InfraSphere.Infrastructure.Identity;
using InfraSphere.UnitTests.Fakes;

namespace InfraSphere.UnitTests;

/// <summary>
/// Builds a fully wired <see cref="AuthService"/>, <see cref="UserService"/> and
/// <see cref="RoleService"/> over the in-memory fakes.
/// </summary>
/// <remarks>
/// The real <see cref="Pbkdf2PasswordHasher"/> is used rather than a fake, so the tests
/// exercise the hashing that will actually run in production. Everything else that would
/// reach outside the process — the clock, the database, email, token generation — is
/// substituted, which is what lets a lockout window or a token expiry be tested in
/// microseconds instead of minutes.
/// </remarks>
public sealed class TestHarness
{
    public TestHarness()
    {
        Store = new FakeStore().SeedCatalogue();
        AccessTokens.Clock = Clock;

        var unitOfWork = new FakeUnitOfWork(Store);
        var users = new FakeUserRepository(Store);
        var roles = new FakeRoleRepository(Store);
        var permissions = new FakePermissionRepository(Store);
        var sites = new FakeSiteRepository(Store);
        var refreshTokens = new FakeRefreshTokenRepository(Store);
        var resetTokens = new FakePasswordResetTokenRepository(Store);
        var audit = new FakeAuditLogger(Store);

        Auth = new AuthService(
            users, roles, refreshTokens, resetTokens, unitOfWork,
            Hasher, AccessTokens, SecureTokens, Clock, Email, audit, RequestContext,
            AuthOptions, JwtOptions);

        Users = new UserService(users, roles, sites, unitOfWork, Hasher, Clock, audit, CurrentUser, AuthOptions);

        Roles = new RoleService(roles, users, permissions, unitOfWork, Clock, audit, CurrentUser);
    }

    public FakeStore Store { get; }

    public FakeClock Clock { get; } = new();

    public FakeEmailSender Email { get; } = new();

    public FakeSecureTokenGenerator SecureTokens { get; } = new();

    public FakeAccessTokenService AccessTokens { get; } = new();

    public FakeCurrentUser CurrentUser { get; } = new();

    public FakeRequestContext RequestContext { get; } = new();

    public Pbkdf2PasswordHasher Hasher { get; } = new();

    public AuthOptions AuthOptions { get; } = new();

    public JwtOptions JwtOptions { get; } = new();

    public AuthService Auth { get; }

    public UserService Users { get; }

    public RoleService Roles { get; }

    /// <summary>Adds an active user whose password is hashed with the real hasher.</summary>
    public User GivenUser(string email, string password, params string[] roles)
    {
        var user = Store.AddUser(email, Hasher.Hash(password), roles);
        Store.FixUpNavigations();
        return user;
    }

    /// <summary>Signs in as <paramref name="user"/> for the purposes of the admin services.</summary>
    public void ActingAs(User user)
    {
        CurrentUser.UserId = user.Id;
        CurrentUser.Email = user.Email;
        CurrentUser.Roles = user.UserRoles.Select(ur => ur.Role.Name).ToArray();
        CurrentUser.Permissions = user.UserRoles
            .SelectMany(ur => ur.Role.RolePermissions)
            .Select(rp => rp.Permission.Name)
            .Distinct()
            .ToArray();
    }

    public bool Audited(string eventType) => Store.AuditEntries.Any(e => e.EventType == eventType);

    /// <summary>Pulls the token out of the reset link the fake email sender captured.</summary>
    public string LastResetToken()
    {
        var url = Email.LastResetUrl ?? throw new InvalidOperationException("No password reset email was sent.");
        const string Marker = "token=";
        var index = url.IndexOf(Marker, StringComparison.Ordinal);
        return Uri.UnescapeDataString(url[(index + Marker.Length)..]);
    }
}
