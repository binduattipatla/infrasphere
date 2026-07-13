using System.Net.Http.Json;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Auth;
using InfraSphere.Domain.Constants;
using Microsoft.EntityFrameworkCore;

namespace InfraSphere.IntegrationTests;

/// <summary>
/// Registration, sign-in, token rotation and the password lifecycle, end to end over HTTP
/// and through the real database.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class AuthFlowTests
{
    private const string GenericFailure = "The email address or password is incorrect.";

    private readonly InfraSphereApiFactory _api;

    public AuthFlowTests(InfraSphereApiFactory api) => _api = api;

    // -----------------------------------------------------------------
    // Registration
    // -----------------------------------------------------------------

    [Fact]
    public async Task Registering_signs_the_user_in_as_a_requester()
    {
        var user = await _api.RegisterAsync();

        user.Session.TokenType.Should().Be("Bearer");
        user.Session.AccessToken.Should().NotBeNullOrWhiteSpace();
        user.Session.RefreshToken.Should().NotBeNullOrWhiteSpace();
        user.Session.User.Roles.Should().Equal(SystemRoles.Requester);
        user.Session.User.Permissions.Should().BeEquivalentTo(Permissions.Helpdesk.Create, Permissions.Helpdesk.Read);

        using var client = _api.Authenticated(user.Session.AccessToken);
        var me = await client.GetAsync("/api/v1/auth/me");

        me.StatusCode.Should().Be(HttpStatusCode.OK);
        var current = await me.ReadAsync<CurrentUserResponse>();
        current.Email.Should().Be(user.Email);
        current.Status.Should().Be("Active");
        current.Roles.Should().Equal(SystemRoles.Requester);
    }

    [Fact]
    public async Task Registering_an_address_twice_is_a_conflict()
    {
        var user = await _api.RegisterAsync();
        using var client = _api.Anonymous();

        var response = await client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest
        {
            // Different case: the address is the same address.
            Email = user.Email.ToUpperInvariant(),
            Password = InfraSphereApiFactory.DefaultPassword,
            ConfirmPassword = InfraSphereApiFactory.DefaultPassword,
            FirstName = "Dana",
            LastName = "Reyes"
        });

        await response.ShouldBeProblemAsync(HttpStatusCode.Conflict, ErrorCodes.EmailAlreadyInUse);
    }

    [Fact]
    public async Task A_password_that_breaks_the_policy_is_refused_with_every_broken_rule()
    {
        using var client = _api.Anonymous();
        const string Weak = "alllowercaseletters";

        var response = await client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest
        {
            Email = InfraSphereApiFactory.UniqueEmail(),
            Password = Weak,
            ConfirmPassword = Weak,
            FirstName = "Dana",
            LastName = "Reyes"
        });

        var problem = await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.PasswordDoesNotMeetPolicy);

        // Uppercase, digit and symbol are all missing; the caller is told all three at once.
        problem.Errors.Should().ContainKey("password").WhoseValue.Should().HaveCountGreaterOrEqualTo(3);
    }

    // -----------------------------------------------------------------
    // Sign-in
    // -----------------------------------------------------------------

    [Fact]
    public async Task Sign_in_ignores_the_case_of_the_address()
    {
        var user = await _api.RegisterAsync();

        var session = await _api.LoginAsync(user.Email.ToUpperInvariant(), user.Password);

        session.User.Id.Should().Be(user.Id);
    }

    [Fact]
    public async Task A_wrong_password_and_an_unknown_address_are_indistinguishable()
    {
        var user = await _api.RegisterAsync();
        using var client = _api.Anonymous();

        var wrongPassword = await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest { Email = user.Email, Password = "Not-The-Password-1!" });
        var unknownAddress = await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest { Email = InfraSphereApiFactory.UniqueEmail(), Password = "Not-The-Password-1!" });

        var first = await wrongPassword.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.InvalidCredentials);
        var second = await unknownAddress.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.InvalidCredentials);

        first.Detail.Should().Be(GenericFailure);
        second.Detail.Should().Be(first.Detail);
        second.Title.Should().Be(first.Title);
    }

    [Fact]
    public async Task Repeated_failures_lock_the_account_and_the_lockout_reveals_nothing()
    {
        var user = await _api.RegisterAsync();
        using var client = _api.Anonymous();

        for (var attempt = 0; attempt < 5; attempt++)
        {
            var failed = await client.PostAsJsonAsync("/api/v1/auth/login",
                new LoginRequest { Email = user.Email, Password = "Not-The-Password-1!" });
            await failed.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.InvalidCredentials);
        }

        // The right password now gets the same answer as a wrong one.
        var locked = await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest { Email = user.Email, Password = user.Password });
        var problem = await locked.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.InvalidCredentials);
        problem.Detail.Should().Be(GenericFailure);

        await _api.WithDbAsync(async db =>
        {
            var stored = await db.Users.AsNoTracking().SingleAsync(u => u.Id == user.Id);
            stored.LockoutEndUtc.Should().BeAfter(DateTime.UtcNow);

            var events = await db.AuditLogs.AsNoTracking()
                .Where(a => a.UserId == user.Id)
                .ToListAsync();

            // The failures are recorded as failures. This is the regression check for the
            // column default that used to overwrite succeeded = false on insert.
            events.Should().Contain(a => a.EventType == AuditEvents.AccountLockedOut && !a.Succeeded);
            events.Should().Contain(a => a.EventType == AuditEvents.LoginBlocked && !a.Succeeded);
            events.Where(a => a.EventType == AuditEvents.LoginFailed).Should().OnlyContain(a => !a.Succeeded);
        });
    }

    // -----------------------------------------------------------------
    // Token rotation
    // -----------------------------------------------------------------

    [Fact]
    public async Task Refreshing_rotates_the_token_and_replaying_the_old_one_ends_every_session()
    {
        var user = await _api.RegisterAsync();
        using var client = _api.Anonymous();

        var refreshed = await client.PostAsJsonAsync("/api/v1/auth/refresh",
            new RefreshTokenRequest { RefreshToken = user.Session.RefreshToken });
        refreshed.StatusCode.Should().Be(HttpStatusCode.OK);

        var next = await refreshed.ReadAsync<AuthResponse>();
        next.RefreshToken.Should().NotBe(user.Session.RefreshToken);
        next.AccessToken.Should().NotBe(user.Session.AccessToken);

        // The original token has been rotated away. Presenting it again is a replay.
        var replay = await client.PostAsJsonAsync("/api/v1/auth/refresh",
            new RefreshTokenRequest { RefreshToken = user.Session.RefreshToken });
        await replay.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.RefreshTokenRevoked);

        // And the replay took the legitimate session down with it.
        var legitimate = await client.PostAsJsonAsync("/api/v1/auth/refresh",
            new RefreshTokenRequest { RefreshToken = next.RefreshToken });
        await legitimate.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.RefreshTokenRevoked);

        await _api.WithDbAsync(async db =>
        {
            var audited = await db.AuditLogs.AsNoTracking()
                .AnyAsync(a => a.UserId == user.Id && a.EventType == AuditEvents.TokenReuseDetected);
            audited.Should().BeTrue();
        });
    }

    [Fact]
    public async Task Only_the_digest_of_a_refresh_token_is_stored()
    {
        var user = await _api.RegisterAsync();

        await _api.WithDbAsync(async db =>
        {
            var stored = await db.RefreshTokens.AsNoTracking().Where(t => t.UserId == user.Id).ToListAsync();

            stored.Should().ContainSingle();
            stored[0].TokenHash.Should().NotBe(user.Session.RefreshToken);
        });
    }

    [Fact]
    public async Task An_unknown_refresh_token_is_refused()
    {
        using var client = _api.Anonymous();

        var response = await client.PostAsJsonAsync("/api/v1/auth/refresh",
            new RefreshTokenRequest { RefreshToken = "never-issued-by-this-api" });

        await response.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.InvalidRefreshToken);
    }

    [Fact]
    public async Task Signing_out_ends_that_session_and_always_reports_success()
    {
        var user = await _api.RegisterAsync();
        using var client = _api.Anonymous();

        var logout = await client.PostAsJsonAsync("/api/v1/auth/logout",
            new RefreshTokenRequest { RefreshToken = user.Session.RefreshToken });
        logout.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var refresh = await client.PostAsJsonAsync("/api/v1/auth/refresh",
            new RefreshTokenRequest { RefreshToken = user.Session.RefreshToken });
        refresh.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // A token that never existed gets the same answer, so the endpoint cannot be used
        // to probe for valid values.
        var unknown = await client.PostAsJsonAsync("/api/v1/auth/logout",
            new RefreshTokenRequest { RefreshToken = "never-issued-by-this-api" });
        unknown.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Signing_out_everywhere_kills_access_tokens_already_issued()
    {
        var user = await _api.RegisterAsync();
        var secondDevice = await _api.LoginAsync(user.Email, user.Password);

        using var first = _api.Authenticated(user.Session.AccessToken);
        using var second = _api.Authenticated(secondDevice.AccessToken);

        (await second.GetAsync("/api/v1/auth/me")).StatusCode.Should().Be(HttpStatusCode.OK);

        var logout = await first.PostAsync("/api/v1/auth/logout-everywhere", content: null);
        logout.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // Neither token has expired. Both are refused because the security stamp moved.
        await (await first.GetAsync("/api/v1/auth/me")).ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.Unauthenticated);
        await (await second.GetAsync("/api/v1/auth/me")).ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.Unauthenticated);

        using var anonymous = _api.Anonymous();
        var refresh = await anonymous.PostAsJsonAsync("/api/v1/auth/refresh",
            new RefreshTokenRequest { RefreshToken = secondDevice.RefreshToken });
        refresh.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // -----------------------------------------------------------------
    // Password lifecycle
    // -----------------------------------------------------------------

    [Fact]
    public async Task Forgot_password_gives_the_same_answer_for_a_known_and_an_unknown_address()
    {
        var user = await _api.RegisterAsync();
        var stranger = InfraSphereApiFactory.UniqueEmail();
        using var client = _api.Anonymous();

        var known = await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new ForgotPasswordRequest { Email = user.Email });
        var unknown = await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new ForgotPasswordRequest { Email = stranger });

        known.StatusCode.Should().Be(HttpStatusCode.OK);
        unknown.StatusCode.Should().Be(HttpStatusCode.OK);
        (await unknown.ReadAsync<MessageResponse>()).Message.Should().Be((await known.ReadAsync<MessageResponse>()).Message);

        _api.Email.WasSentResetLink(user.Email).Should().BeTrue();
        _api.Email.WasSentResetLink(stranger).Should().BeFalse();
    }

    [Fact]
    public async Task Resetting_a_password_ends_every_session_and_the_link_works_once()
    {
        const string NewPassword = "Granite-Lantern-42?";

        var user = await _api.RegisterAsync();
        using var client = _api.Anonymous();

        await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new ForgotPasswordRequest { Email = user.Email });
        var token = _api.Email.ResetTokenFor(user.Email);

        var reset = await client.PostAsJsonAsync("/api/v1/auth/reset-password", new ResetPasswordRequest
        {
            Token = token,
            NewPassword = NewPassword,
            ConfirmPassword = NewPassword
        });
        reset.StatusCode.Should().Be(HttpStatusCode.OK);

        // The old password is dead, the new one works.
        var oldPassword = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest { Email = user.Email, Password = user.Password });
        await oldPassword.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.InvalidCredentials);
        (await _api.LoginAsync(user.Email, NewPassword)).User.Id.Should().Be(user.Id);

        // The session that existed before the reset is over, access token and refresh token both.
        using var oldSession = _api.Authenticated(user.Session.AccessToken);
        (await oldSession.GetAsync("/api/v1/auth/me")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var oldRefresh = await client.PostAsJsonAsync("/api/v1/auth/refresh",
            new RefreshTokenRequest { RefreshToken = user.Session.RefreshToken });
        oldRefresh.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // The link is single-use.
        var again = await client.PostAsJsonAsync("/api/v1/auth/reset-password", new ResetPasswordRequest
        {
            Token = token,
            NewPassword = "Another-Lantern-43?",
            ConfirmPassword = "Another-Lantern-43?"
        });
        await again.ShouldBeProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.InvalidResetToken);

        _api.Email.PasswordChangedNoticesFor(user.Email).Should().Be(1);
    }

    [Fact]
    public async Task Asking_for_a_second_reset_link_retires_the_first()
    {
        var user = await _api.RegisterAsync();
        using var client = _api.Anonymous();

        await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new ForgotPasswordRequest { Email = user.Email });
        var first = _api.Email.ResetTokenFor(user.Email);

        await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new ForgotPasswordRequest { Email = user.Email });
        var second = _api.Email.ResetTokenFor(user.Email);
        second.Should().NotBe(first);

        var stale = await client.PostAsJsonAsync("/api/v1/auth/reset-password", new ResetPasswordRequest
        {
            Token = first,
            NewPassword = "Granite-Lantern-42?",
            ConfirmPassword = "Granite-Lantern-42?"
        });

        await stale.ShouldBeProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.InvalidResetToken);
    }

    [Fact]
    public async Task Changing_a_password_needs_the_current_one_and_ends_other_sessions()
    {
        const string NewPassword = "Granite-Lantern-42?";

        var user = await _api.RegisterAsync();
        using var client = _api.Authenticated(user.Session.AccessToken);

        var wrong = await client.PostAsJsonAsync("/api/v1/auth/change-password", new ChangePasswordRequest
        {
            CurrentPassword = "Not-The-Password-1!",
            NewPassword = NewPassword,
            ConfirmPassword = NewPassword
        });
        var problem = await wrong.ShouldBeProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.InvalidCredentials);
        problem.Errors.Should().ContainKey("currentPassword");

        var same = await client.PostAsJsonAsync("/api/v1/auth/change-password", new ChangePasswordRequest
        {
            CurrentPassword = user.Password,
            NewPassword = user.Password,
            ConfirmPassword = user.Password
        });
        await same.ShouldBeProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.PasswordReused);

        var changed = await client.PostAsJsonAsync("/api/v1/auth/change-password", new ChangePasswordRequest
        {
            CurrentPassword = user.Password,
            NewPassword = NewPassword,
            ConfirmPassword = NewPassword
        });
        changed.StatusCode.Should().Be(HttpStatusCode.OK);

        // The token that made the change carries the old stamp, so it is dead too.
        (await client.GetAsync("/api/v1/auth/me")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await _api.LoginAsync(user.Email, NewPassword)).User.Id.Should().Be(user.Id);
    }

    [Fact]
    public async Task The_endpoints_that_need_a_session_refuse_an_anonymous_caller()
    {
        using var client = _api.Anonymous();

        await (await client.GetAsync("/api/v1/auth/me"))
            .ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.Unauthenticated);
        await (await client.PostAsync("/api/v1/auth/logout-everywhere", content: null))
            .ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.Unauthenticated);
    }
}
