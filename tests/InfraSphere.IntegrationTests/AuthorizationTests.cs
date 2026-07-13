using System.Net.Http.Json;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Auth;
using InfraSphere.Application.DTOs.Users;
using InfraSphere.Domain.Constants;
using InfraSphere.Domain.Enums;

namespace InfraSphere.IntegrationTests;

/// <summary>
/// Permission enforcement and revocation: who gets in, who does not, and how quickly a
/// change of authority bites.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class AuthorizationTests
{
    private readonly InfraSphereApiFactory _api;

    public AuthorizationTests(InfraSphereApiFactory api) => _api = api;

    [Fact]
    public async Task An_anonymous_caller_gets_a_401_with_a_body_and_a_challenge()
    {
        using var client = _api.Anonymous();

        var response = await client.GetAsync("/api/v1/users");

        await response.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.Unauthenticated);
        response.Headers.WwwAuthenticate.Should().ContainSingle().Which.Scheme.Should().Be("Bearer");
    }

    [Theory]
    [InlineData("not-a-jwt")]
    [InlineData("eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJzdWIiOiIxMjM0NTY3ODkwIn0.dozjgNryP4J3jVmNHl0w5N_XgL0n3I9PlFUP0THsR8U")]
    public async Task A_token_this_api_did_not_sign_is_refused(string token)
    {
        using var client = _api.Authenticated(token);

        var response = await client.GetAsync("/api/v1/auth/me");

        await response.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.Unauthenticated);
    }

    [Fact]
    public async Task A_user_without_the_permission_gets_a_403_with_a_body()
    {
        var requester = await _api.RegisterAsync();
        using var client = _api.Authenticated(requester.Session.AccessToken);

        await (await client.GetAsync("/api/v1/users"))
            .ShouldBeProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.PermissionDenied);
        await (await client.GetAsync("/api/v1/roles"))
            .ShouldBeProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.PermissionDenied);
    }

    [Fact]
    public async Task The_bootstrap_administrator_holds_every_permission()
    {
        var session = await _api.LoginAsync(InfraSphereApiFactory.AdminEmail, InfraSphereApiFactory.AdminPassword);

        session.User.Roles.Should().Equal(SystemRoles.SystemAdministrator);
        session.User.Permissions.Should().BeEquivalentTo(Permissions.AllNames);
    }

    [Fact]
    public async Task A_read_permission_does_not_grant_a_write()
    {
        // Facility Manager reads users but cannot create them.
        var manager = await _api.CreateUserAsync(SystemRoles.FacilityManager);
        using var client = _api.Authenticated(manager.Session.AccessToken);

        (await client.GetAsync("/api/v1/users")).StatusCode.Should().Be(HttpStatusCode.OK);

        var create = await client.PostAsJsonAsync("/api/v1/users", new CreateUserRequest
        {
            Email = InfraSphereApiFactory.UniqueEmail(),
            FirstName = "No",
            LastName = "Entry"
        });

        await create.ShouldBeProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.PermissionDenied);
    }

    [Fact]
    public async Task A_policy_exists_for_a_permission_the_moment_an_attribute_names_it()
    {
        // assets.retire guards no real endpoint yet and was never registered as a policy.
        var technician = await _api.CreateUserAsync(SystemRoles.Technician);
        var manager = await _api.CreateUserAsync(SystemRoles.FacilityManager);

        using var without = _api.Authenticated(technician.Session.AccessToken);
        using var with = _api.Authenticated(manager.Session.AccessToken);

        await (await without.GetAsync("/api/v1/_faults/needs-assets-retire"))
            .ShouldBeProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.PermissionDenied);
        (await with.GetAsync("/api/v1/_faults/needs-assets-retire")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Changing_a_users_roles_invalidates_their_token_and_the_next_one_carries_the_new_authority()
    {
        var user = await _api.CreateUserAsync(SystemRoles.Technician);
        using var admin = await _api.AdminClientAsync();
        using var before = _api.Authenticated(user.Session.AccessToken);

        (await before.GetAsync("/api/v1/users")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var assign = await admin.PutJsonAsync($"/api/v1/users/{user.Id}/roles",
            new AssignRolesRequest { Roles = new[] { SystemRoles.FacilityManager } });
        assign.StatusCode.Should().Be(HttpStatusCode.OK);
        (await assign.ReadAsync<UserDetailResponse>()).Roles.Should().Equal(SystemRoles.FacilityManager);

        // The old token still says Technician. It is refused outright rather than honoured.
        await (await before.GetAsync("/api/v1/auth/me"))
            .ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.Unauthenticated);

        var session = await _api.LoginAsync(user.Email, user.Password);
        session.User.Roles.Should().Equal(SystemRoles.FacilityManager);

        using var after = _api.Authenticated(session.AccessToken);
        (await after.GetAsync("/api/v1/users")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Suspending_an_account_ends_its_sessions_and_blocks_sign_in_until_it_is_restored()
    {
        var user = await _api.CreateUserAsync(SystemRoles.Technician);
        using var admin = await _api.AdminClientAsync();
        using var client = _api.Authenticated(user.Session.AccessToken);

        var suspend = await admin.PutJsonAsync($"/api/v1/users/{user.Id}/status",
            new UpdateUserStatusRequest { Status = UserStatus.Suspended, Reason = "Left the contract" });
        suspend.StatusCode.Should().Be(HttpStatusCode.OK);
        (await suspend.ReadAsync<UserDetailResponse>()).Status.Should().Be("Suspended");

        (await client.GetAsync("/api/v1/auth/me")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        using var anonymous = _api.Anonymous();
        var login = await anonymous.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest { Email = user.Email, Password = user.Password });
        await login.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.AccountNotActive);

        var refresh = await anonymous.PostAsJsonAsync("/api/v1/auth/refresh",
            new RefreshTokenRequest { RefreshToken = user.Session.RefreshToken });
        await refresh.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.AccountNotActive);

        var restore = await admin.PutJsonAsync($"/api/v1/users/{user.Id}/status",
            new UpdateUserStatusRequest { Status = UserStatus.Active });
        restore.StatusCode.Should().Be(HttpStatusCode.OK);

        (await _api.LoginAsync(user.Email, user.Password)).User.Id.Should().Be(user.Id);
    }

    [Fact]
    public async Task A_suspended_account_is_not_revealed_to_someone_who_does_not_know_the_password()
    {
        var user = await _api.CreateUserAsync(SystemRoles.Technician);
        using var admin = await _api.AdminClientAsync();

        await admin.PutJsonAsync($"/api/v1/users/{user.Id}/status",
            new UpdateUserStatusRequest { Status = UserStatus.Suspended });

        using var anonymous = _api.Anonymous();
        var login = await anonymous.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest { Email = user.Email, Password = "Not-The-Password-1!" });

        await login.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.InvalidCredentials);
    }
}
