using FluentAssertions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Auth;
using InfraSphere.Domain.Constants;
using InfraSphere.Domain.Enums;
using Xunit;

namespace InfraSphere.UnitTests;

/// <summary>
/// Behaviour of the authentication endpoints.
/// </summary>
/// <remarks>
/// These are written against observable behaviour — what a caller gets back, what ends up
/// in the store — rather than against which collaborator was called. That way a change to
/// how <c>AuthService</c> is put together does not break the suite, but a change to what
/// it does will.
/// </remarks>
public sealed class AuthServiceTests
{
    private const string GoodPassword = "Harbour-Kestrel-7!";
    private const string OtherPassword = "Lantern-Quarry-4?";

    private static RegisterRequest ValidRegistration(string email = "dana.reyes@infrasphere.io", string? password = null) => new()
    {
        Email = email,
        Password = password ?? GoodPassword,
        ConfirmPassword = password ?? GoodPassword,
        FirstName = "Dana",
        LastName = "Reyes"
    };

    // -----------------------------------------------------------------
    // Registration
    // -----------------------------------------------------------------

    [Fact]
    public async Task Register_creates_an_active_account_and_signs_the_user_in()
    {
        var harness = new TestHarness();

        var result = await harness.Auth.RegisterAsync(ValidRegistration());

        result.Succeeded.Should().BeTrue();
        result.Value!.RequiresEmailConfirmation.Should().BeFalse();
        result.Value.Session.Should().NotBeNull();
        result.Value.Session!.AccessToken.Should().NotBeNullOrEmpty();
        result.Value.Session.RefreshToken.Should().NotBeNullOrEmpty();
        result.Value.Session.User.Roles.Should().ContainSingle().Which.Should().Be(SystemRoles.Requester);
        harness.Email.WelcomeMessages.Should().Be(1);
        harness.Audited(AuditEvents.UserRegistered).Should().BeTrue();
    }

    [Fact]
    public async Task Register_never_stores_the_password_in_the_clear()
    {
        var harness = new TestHarness();

        await harness.Auth.RegisterAsync(ValidRegistration());

        var user = harness.Store.Users.Single();
        user.PasswordHash.Should().NotContain(GoodPassword);
        user.PasswordHash.Should().StartWith("PBKDF2$");
        harness.Hasher.Verify(user.PasswordHash, GoodPassword).Should().Be(Application.Abstractions.PasswordVerificationResult.Success);
    }

    [Fact]
    public async Task Register_normalises_the_email_but_preserves_what_the_user_typed()
    {
        var harness = new TestHarness();

        await harness.Auth.RegisterAsync(ValidRegistration("Dana.Reyes@InfraSphere.io"));

        var user = harness.Store.Users.Single();
        user.Email.Should().Be("Dana.Reyes@InfraSphere.io");
        user.NormalizedEmail.Should().Be("DANA.REYES@INFRASPHERE.IO");
    }

    [Fact]
    public async Task Register_rejects_an_address_that_differs_only_by_case()
    {
        var harness = new TestHarness();
        await harness.Auth.RegisterAsync(ValidRegistration("dana@infrasphere.io"));

        var second = await harness.Auth.RegisterAsync(ValidRegistration("DANA@infrasphere.io"));

        second.Status.Should().Be(ResultStatus.Conflict);
        second.Code.Should().Be(ErrorCodes.EmailAlreadyInUse);
    }

    [Theory]
    [InlineData("short1!A", "shorter than the minimum length")]
    [InlineData("alllowercase123!", "no uppercase letter")]
    [InlineData("ALLUPPERCASE123!", "no lowercase letter")]
    [InlineData("NoDigitsInHere!!", "no digit")]
    [InlineData("NoSymbolsInHere1", "no symbol")]
    [InlineData("Password123!xyz", "contains a common word")]
    public async Task Register_rejects_a_password_that_fails_the_policy(string password, string reason)
    {
        var harness = new TestHarness();

        var result = await harness.Auth.RegisterAsync(ValidRegistration(password: password));

        result.Status.Should().Be(ResultStatus.ValidationFailed, "because the password {0}", reason);
        result.Code.Should().Be(ErrorCodes.PasswordDoesNotMeetPolicy);
        result.Errors.Should().ContainKey(nameof(RegisterRequest.Password));
    }

    [Fact]
    public async Task Register_reports_every_broken_password_rule_at_once()
    {
        var harness = new TestHarness();

        var result = await harness.Auth.RegisterAsync(ValidRegistration(password: "abc"));

        // Fixing one rule at a time, guided by one message at a time, is a miserable
        // experience — the user should see the whole list.
        result.Errors[nameof(RegisterRequest.Password)].Length.Should().BeGreaterThan(1);
    }

    [Fact]
    public async Task Register_rejects_a_password_containing_the_users_own_email()
    {
        var harness = new TestHarness();

        var result = await harness.Auth.RegisterAsync(ValidRegistration("brightwater@infrasphere.io", "Brightwater-99!"));

        result.Code.Should().Be(ErrorCodes.PasswordDoesNotMeetPolicy);
    }

    [Fact]
    public async Task Register_is_refused_when_self_registration_is_turned_off()
    {
        var harness = new TestHarness();
        harness.AuthOptions.SelfRegistrationEnabled = false;

        var result = await harness.Auth.RegisterAsync(ValidRegistration());

        result.Status.Should().Be(ResultStatus.Forbidden);
        result.Code.Should().Be(ErrorCodes.SelfRegistrationDisabled);
        harness.Store.Users.Should().BeEmpty();
    }

    [Fact]
    public async Task Register_withholds_the_session_when_email_confirmation_is_required()
    {
        var harness = new TestHarness();
        harness.AuthOptions.RequireEmailConfirmation = true;

        var result = await harness.Auth.RegisterAsync(ValidRegistration());

        result.Succeeded.Should().BeTrue();
        result.Value!.RequiresEmailConfirmation.Should().BeTrue();
        result.Value.Session.Should().BeNull();
        harness.Store.Users.Single().Status.Should().Be(UserStatus.PendingActivation);
        harness.Store.RefreshTokens.Should().BeEmpty();
    }

    // -----------------------------------------------------------------
    // Sign-in
    // -----------------------------------------------------------------

    [Fact]
    public async Task Login_succeeds_regardless_of_email_casing()
    {
        var harness = new TestHarness();
        harness.GivenUser("dana@infrasphere.io", GoodPassword, SystemRoles.Requester);

        var result = await harness.Auth.LoginAsync(new LoginRequest { Email = "DANA@InfraSphere.IO", Password = GoodPassword });

        result.Succeeded.Should().BeTrue();
        result.Value!.TokenType.Should().Be("Bearer");
        harness.Audited(AuditEvents.LoginSucceeded).Should().BeTrue();
    }

    [Fact]
    public async Task Login_records_the_moment_of_sign_in()
    {
        var harness = new TestHarness();
        var user = harness.GivenUser("dana@infrasphere.io", GoodPassword, SystemRoles.Requester);

        await harness.Auth.LoginAsync(new LoginRequest { Email = user.Email, Password = GoodPassword });

        user.LastLoginAtUtc.Should().Be(harness.Clock.UtcNow);
    }

    [Fact]
    public async Task Login_gives_the_same_answer_for_an_unknown_account_and_a_wrong_password()
    {
        // The single most important property of this endpoint: it must not be usable to
        // discover which email addresses have accounts.
        var harness = new TestHarness();
        harness.GivenUser("dana@infrasphere.io", GoodPassword, SystemRoles.Requester);

        var unknownAccount = await harness.Auth.LoginAsync(new LoginRequest { Email = "nobody@infrasphere.io", Password = GoodPassword });
        var wrongPassword = await harness.Auth.LoginAsync(new LoginRequest { Email = "dana@infrasphere.io", Password = OtherPassword });

        unknownAccount.Status.Should().Be(ResultStatus.Unauthorized);
        unknownAccount.Code.Should().Be(wrongPassword.Code);
        unknownAccount.Message.Should().Be(wrongPassword.Message);
    }

    [Theory]
    [InlineData(UserStatus.Suspended, ErrorCodes.AccountNotActive)]
    [InlineData(UserStatus.Deactivated, ErrorCodes.AccountNotActive)]
    [InlineData(UserStatus.PendingActivation, ErrorCodes.EmailNotConfirmed)]
    public async Task Login_refuses_an_account_that_is_not_active(UserStatus status, string expectedCode)
    {
        var harness = new TestHarness();
        var user = harness.GivenUser("dana@infrasphere.io", GoodPassword, SystemRoles.Requester);
        user.Status = status;

        var result = await harness.Auth.LoginAsync(new LoginRequest { Email = user.Email, Password = GoodPassword });

        result.Code.Should().Be(expectedCode);
    }

    [Fact]
    public async Task Login_stores_only_a_hash_of_the_refresh_token()
    {
        var harness = new TestHarness();
        var user = harness.GivenUser("dana@infrasphere.io", GoodPassword, SystemRoles.Requester);

        var result = await harness.Auth.LoginAsync(new LoginRequest { Email = user.Email, Password = GoodPassword });

        harness.Store.RefreshTokens.Single().TokenHash.Should().NotBe(result.Value!.RefreshToken);
    }

    // -----------------------------------------------------------------
    // Lockout
    // -----------------------------------------------------------------

    [Fact]
    public async Task Repeated_failures_lock_the_account_without_telling_the_caller()
    {
        var harness = new TestHarness();
        var user = harness.GivenUser("dana@infrasphere.io", GoodPassword, SystemRoles.Requester);

        for (var attempt = 0; attempt < harness.AuthOptions.MaxFailedAccessAttempts; attempt++)
        {
            await harness.Auth.LoginAsync(new LoginRequest { Email = user.Email, Password = OtherPassword });
        }

        user.IsLockedOut(harness.Clock.UtcNow).Should().BeTrue();
        harness.Audited(AuditEvents.AccountLockedOut).Should().BeTrue();

        // Even the right password gets the generic answer while the window is open: the
        // lockout must not confirm the address exists, nor that a guess was correct.
        var afterLock = await harness.Auth.LoginAsync(new LoginRequest { Email = user.Email, Password = GoodPassword });
        afterLock.Code.Should().Be(ErrorCodes.InvalidCredentials);
        afterLock.Message.Should().Be("The email address or password is incorrect.");
        harness.Store.RefreshTokens.Should().BeEmpty();
    }

    [Fact]
    public async Task A_lockout_expires_without_administrator_action()
    {
        var harness = new TestHarness();
        var user = harness.GivenUser("dana@infrasphere.io", GoodPassword, SystemRoles.Requester);

        for (var attempt = 0; attempt < harness.AuthOptions.MaxFailedAccessAttempts; attempt++)
        {
            await harness.Auth.LoginAsync(new LoginRequest { Email = user.Email, Password = OtherPassword });
        }

        harness.Clock.Advance(harness.AuthOptions.LockoutDuration.Add(TimeSpan.FromMinutes(1)));
        var result = await harness.Auth.LoginAsync(new LoginRequest { Email = user.Email, Password = GoodPassword });

        result.Succeeded.Should().BeTrue();
        user.AccessFailedCount.Should().Be(0);
        user.LockoutEndUtc.Should().BeNull();
    }

    [Fact]
    public async Task Lockout_can_be_turned_off()
    {
        var harness = new TestHarness();
        harness.AuthOptions.MaxFailedAccessAttempts = 0;
        var user = harness.GivenUser("dana@infrasphere.io", GoodPassword, SystemRoles.Requester);

        for (var attempt = 0; attempt < 20; attempt++)
        {
            await harness.Auth.LoginAsync(new LoginRequest { Email = user.Email, Password = OtherPassword });
        }

        user.IsLockedOut(harness.Clock.UtcNow).Should().BeFalse();
    }

    // -----------------------------------------------------------------
    // Refresh
    // -----------------------------------------------------------------

    [Fact]
    public async Task Refresh_rotates_the_token_and_records_its_replacement()
    {
        var harness = new TestHarness();
        var user = harness.GivenUser("fm@infrasphere.io", GoodPassword, SystemRoles.FacilityManager);
        var login = await harness.Auth.LoginAsync(new LoginRequest { Email = user.Email, Password = GoodPassword });
        var original = login.Value!.RefreshToken;

        var refreshed = await harness.Auth.RefreshAsync(new RefreshTokenRequest { RefreshToken = original });

        refreshed.Succeeded.Should().BeTrue();
        refreshed.Value!.RefreshToken.Should().NotBe(original);

        var originalRow = harness.Store.RefreshTokens.Single(t => t.TokenHash == harness.SecureTokens.Hash(original));
        originalRow.IsRevoked.Should().BeTrue();
        originalRow.RevocationReason.Should().Be("rotated");
        originalRow.ReplacedByTokenHash.Should().Be(harness.SecureTokens.Hash(refreshed.Value.RefreshToken));
    }

    [Fact]
    public async Task Replaying_a_rotated_refresh_token_revokes_every_session()
    {
        // A rotated token turning up again means the value leaked. There is no way to
        // tell the thief from the legitimate client, so both are signed out.
        var harness = new TestHarness();
        var user = harness.GivenUser("fm@infrasphere.io", GoodPassword, SystemRoles.FacilityManager);
        var login = await harness.Auth.LoginAsync(new LoginRequest { Email = user.Email, Password = GoodPassword });
        var stolen = login.Value!.RefreshToken;
        var legitimate = (await harness.Auth.RefreshAsync(new RefreshTokenRequest { RefreshToken = stolen })).Value!.RefreshToken;

        var replay = await harness.Auth.RefreshAsync(new RefreshTokenRequest { RefreshToken = stolen });

        replay.Code.Should().Be(ErrorCodes.RefreshTokenRevoked);
        harness.Audited(AuditEvents.TokenReuseDetected).Should().BeTrue();
        harness.Store.RefreshTokens.Should().OnlyContain(t => t.RevokedAtUtc != null);

        var legitimateAfterwards = await harness.Auth.RefreshAsync(new RefreshTokenRequest { RefreshToken = legitimate });
        legitimateAfterwards.Succeeded.Should().BeFalse();
    }

    [Fact]
    public async Task Refresh_refuses_an_expired_token()
    {
        var harness = new TestHarness();
        var user = harness.GivenUser("fm@infrasphere.io", GoodPassword, SystemRoles.FacilityManager);
        var login = await harness.Auth.LoginAsync(new LoginRequest { Email = user.Email, Password = GoodPassword });

        harness.Clock.Advance(harness.JwtOptions.RefreshTokenLifetime.Add(TimeSpan.FromMinutes(1)));
        var result = await harness.Auth.RefreshAsync(new RefreshTokenRequest { RefreshToken = login.Value!.RefreshToken });

        result.Code.Should().Be(ErrorCodes.RefreshTokenExpired);
    }

    [Fact]
    public async Task Refresh_refuses_an_unknown_token()
    {
        var harness = new TestHarness();

        var result = await harness.Auth.RefreshAsync(new RefreshTokenRequest { RefreshToken = "never-issued" });

        result.Code.Should().Be(ErrorCodes.InvalidRefreshToken);
    }

    [Fact]
    public async Task Refresh_refuses_a_user_who_has_since_been_suspended()
    {
        var harness = new TestHarness();
        var user = harness.GivenUser("fm@infrasphere.io", GoodPassword, SystemRoles.FacilityManager);
        var login = await harness.Auth.LoginAsync(new LoginRequest { Email = user.Email, Password = GoodPassword });

        user.Status = UserStatus.Suspended;
        var result = await harness.Auth.RefreshAsync(new RefreshTokenRequest { RefreshToken = login.Value!.RefreshToken });

        result.Code.Should().Be(ErrorCodes.AccountNotActive);
    }

    // -----------------------------------------------------------------
    // Logout
    // -----------------------------------------------------------------

    [Fact]
    public async Task Logout_reports_success_for_an_unknown_token()
    {
        var harness = new TestHarness();

        var result = await harness.Auth.LogoutAsync(new RefreshTokenRequest { RefreshToken = "never-issued" });

        // The caller's intent — end this session — is satisfied either way, and saying
        // "no such token" would let an anonymous caller probe for valid values.
        result.Succeeded.Should().BeTrue();
    }

    [Fact]
    public async Task Logout_everywhere_revokes_every_session_and_rotates_the_stamp()
    {
        var harness = new TestHarness();
        var user = harness.GivenUser("fm@infrasphere.io", GoodPassword, SystemRoles.FacilityManager);
        await harness.Auth.LoginAsync(new LoginRequest { Email = user.Email, Password = GoodPassword });
        await harness.Auth.LoginAsync(new LoginRequest { Email = user.Email, Password = GoodPassword });
        var stampBefore = user.SecurityStamp;

        await harness.Auth.LogoutEverywhereAsync(user.Id);

        harness.Store.RefreshTokens.Should().OnlyContain(t => t.RevokedAtUtc != null);
        user.SecurityStamp.Should().NotBe(stampBefore);
    }

    // -----------------------------------------------------------------
    // Password reset
    // -----------------------------------------------------------------

    [Fact]
    public async Task Forgot_password_answers_identically_for_known_and_unknown_addresses()
    {
        var harness = new TestHarness();
        harness.GivenUser("dana@infrasphere.io", GoodPassword, SystemRoles.Requester);

        var unknown = await harness.Auth.ForgotPasswordAsync(new ForgotPasswordRequest { Email = "nobody@infrasphere.io" });
        var known = await harness.Auth.ForgotPasswordAsync(new ForgotPasswordRequest { Email = "dana@infrasphere.io" });

        unknown.Succeeded.Should().BeTrue();
        known.Value!.Message.Should().Be(unknown.Value!.Message);
    }

    [Fact]
    public async Task Forgot_password_sends_nothing_for_an_unknown_address()
    {
        var harness = new TestHarness();

        await harness.Auth.ForgotPasswordAsync(new ForgotPasswordRequest { Email = "nobody@infrasphere.io" });

        harness.Email.LastResetUrl.Should().BeNull();
        harness.Store.PasswordResetTokens.Should().BeEmpty();
    }

    [Fact]
    public async Task Reset_password_ends_every_session_and_rotates_the_stamp()
    {
        var harness = new TestHarness();
        var user = harness.GivenUser("dana@infrasphere.io", GoodPassword, SystemRoles.Requester);
        await harness.Auth.LoginAsync(new LoginRequest { Email = user.Email, Password = GoodPassword });
        var stampBefore = user.SecurityStamp;

        await harness.Auth.ForgotPasswordAsync(new ForgotPasswordRequest { Email = user.Email });
        var result = await harness.Auth.ResetPasswordAsync(new ResetPasswordRequest
        {
            Token = harness.LastResetToken(),
            NewPassword = OtherPassword,
            ConfirmPassword = OtherPassword
        });

        result.Succeeded.Should().BeTrue();
        user.SecurityStamp.Should().NotBe(stampBefore);
        harness.Store.RefreshTokens.Should().OnlyContain(t => t.RevokedAtUtc != null);
        harness.Email.PasswordChangedNotices.Should().Be(1);

        (await harness.Auth.LoginAsync(new LoginRequest { Email = user.Email, Password = GoodPassword })).Succeeded.Should().BeFalse();
        (await harness.Auth.LoginAsync(new LoginRequest { Email = user.Email, Password = OtherPassword })).Succeeded.Should().BeTrue();
    }

    [Fact]
    public async Task A_reset_token_can_only_be_used_once()
    {
        var harness = new TestHarness();
        var user = harness.GivenUser("dana@infrasphere.io", GoodPassword, SystemRoles.Requester);
        await harness.Auth.ForgotPasswordAsync(new ForgotPasswordRequest { Email = user.Email });
        var token = harness.LastResetToken();

        await harness.Auth.ResetPasswordAsync(new ResetPasswordRequest { Token = token, NewPassword = OtherPassword, ConfirmPassword = OtherPassword });
        var second = await harness.Auth.ResetPasswordAsync(new ResetPasswordRequest
        {
            Token = token,
            NewPassword = "Third-Passphrase-8!",
            ConfirmPassword = "Third-Passphrase-8!"
        });

        second.Code.Should().Be(ErrorCodes.InvalidResetToken);
    }

    [Fact]
    public async Task Requesting_a_new_reset_link_retires_the_previous_one()
    {
        var harness = new TestHarness();
        var user = harness.GivenUser("dana@infrasphere.io", GoodPassword, SystemRoles.Requester);

        await harness.Auth.ForgotPasswordAsync(new ForgotPasswordRequest { Email = user.Email });
        var first = harness.LastResetToken();
        await harness.Auth.ForgotPasswordAsync(new ForgotPasswordRequest { Email = user.Email });

        var result = await harness.Auth.ResetPasswordAsync(new ResetPasswordRequest
        {
            Token = first,
            NewPassword = OtherPassword,
            ConfirmPassword = OtherPassword
        });

        result.Code.Should().Be(ErrorCodes.InvalidResetToken);
    }

    [Fact]
    public async Task An_expired_reset_token_is_refused()
    {
        var harness = new TestHarness();
        var user = harness.GivenUser("dana@infrasphere.io", GoodPassword, SystemRoles.Requester);
        await harness.Auth.ForgotPasswordAsync(new ForgotPasswordRequest { Email = user.Email });

        harness.Clock.Advance(harness.AuthOptions.PasswordResetTokenLifetime.Add(TimeSpan.FromMinutes(1)));
        var result = await harness.Auth.ResetPasswordAsync(new ResetPasswordRequest
        {
            Token = harness.LastResetToken(),
            NewPassword = OtherPassword,
            ConfirmPassword = OtherPassword
        });

        result.Code.Should().Be(ErrorCodes.InvalidResetToken);
    }

    [Fact]
    public async Task Reset_password_refuses_to_reuse_the_current_password()
    {
        var harness = new TestHarness();
        var user = harness.GivenUser("dana@infrasphere.io", GoodPassword, SystemRoles.Requester);
        await harness.Auth.ForgotPasswordAsync(new ForgotPasswordRequest { Email = user.Email });

        var result = await harness.Auth.ResetPasswordAsync(new ResetPasswordRequest
        {
            Token = harness.LastResetToken(),
            NewPassword = GoodPassword,
            ConfirmPassword = GoodPassword
        });

        result.Code.Should().Be(ErrorCodes.PasswordReused);
    }

    // -----------------------------------------------------------------
    // Change password
    // -----------------------------------------------------------------

    [Fact]
    public async Task Change_password_requires_the_current_one()
    {
        var harness = new TestHarness();
        var user = harness.GivenUser("dana@infrasphere.io", GoodPassword, SystemRoles.Requester);

        var result = await harness.Auth.ChangePasswordAsync(user.Id, new ChangePasswordRequest
        {
            CurrentPassword = "Not-The-Password-1!",
            NewPassword = OtherPassword,
            ConfirmPassword = OtherPassword
        });

        result.Code.Should().Be(ErrorCodes.InvalidCredentials);
    }

    [Fact]
    public async Task Change_password_ends_other_sessions()
    {
        var harness = new TestHarness();
        var user = harness.GivenUser("dana@infrasphere.io", GoodPassword, SystemRoles.Requester);
        await harness.Auth.LoginAsync(new LoginRequest { Email = user.Email, Password = GoodPassword });

        var result = await harness.Auth.ChangePasswordAsync(user.Id, new ChangePasswordRequest
        {
            CurrentPassword = GoodPassword,
            NewPassword = OtherPassword,
            ConfirmPassword = OtherPassword
        });

        result.Succeeded.Should().BeTrue();
        harness.Store.RefreshTokens.Should().OnlyContain(t => t.RevokedAtUtc != null);
        harness.Email.PasswordChangedNotices.Should().Be(1);
    }

    // -----------------------------------------------------------------
    // Effective permissions
    // -----------------------------------------------------------------

    [Fact]
    public async Task A_token_carries_the_union_of_the_users_roles_permissions()
    {
        var harness = new TestHarness();
        var user = harness.GivenUser("multi@infrasphere.io", GoodPassword, SystemRoles.Technician, SystemRoles.HelpdeskAgent);

        var login = await harness.Auth.LoginAsync(new LoginRequest { Email = user.Email, Password = GoodPassword });
        var permissions = login.Value!.User.Permissions;

        permissions.Should().Contain(Permissions.Maintenance.Complete, "the Technician role grants it");
        permissions.Should().Contain(Permissions.Helpdesk.Resolve, "the Helpdesk Agent role grants it");
        permissions.Should().OnlyHaveUniqueItems("a permission granted by both roles must appear once");
        permissions.Should().BeInAscendingOrder(StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_technician_does_not_receive_supervisor_permissions()
    {
        var harness = new TestHarness();
        var user = harness.GivenUser("tech@infrasphere.io", GoodPassword, SystemRoles.Technician);

        var login = await harness.Auth.LoginAsync(new LoginRequest { Email = user.Email, Password = GoodPassword });

        login.Value!.User.Permissions.Should().NotContain(Permissions.Maintenance.Approve);
        login.Value.User.Permissions.Should().NotContain(Permissions.Users.Create);
        login.Value.User.Permissions.Should().NotContain(Permissions.Platform.GlobalScope);
    }

    [Fact]
    public async Task The_system_administrator_holds_the_whole_catalogue()
    {
        var harness = new TestHarness();
        var user = harness.GivenUser("admin@infrasphere.io", GoodPassword, SystemRoles.SystemAdministrator);

        var login = await harness.Auth.LoginAsync(new LoginRequest { Email = user.Email, Password = GoodPassword });

        login.Value!.User.Permissions.Should().HaveCount(Permissions.All.Count);
    }

    [Fact]
    public async Task Me_reports_the_same_permissions_as_the_sign_in_response()
    {
        var harness = new TestHarness();
        var user = harness.GivenUser("tech@infrasphere.io", GoodPassword, SystemRoles.Technician);
        var login = await harness.Auth.LoginAsync(new LoginRequest { Email = user.Email, Password = GoodPassword });

        var me = await harness.Auth.GetCurrentUserAsync(user.Id);

        me.Value!.Permissions.Should().Equal(login.Value!.User.Permissions);
        me.Value.Roles.Should().Equal(login.Value.User.Roles);
    }

    [Fact]
    public async Task A_token_carries_the_users_current_security_stamp()
    {
        var harness = new TestHarness();
        var user = harness.GivenUser("tech@infrasphere.io", GoodPassword, SystemRoles.Technician);

        await harness.Auth.LoginAsync(new LoginRequest { Email = user.Email, Password = GoodPassword });

        harness.AccessTokens.Issued.Should().ContainSingle()
            .Which.SecurityStamp.Should().Be(user.SecurityStamp);
    }
}
