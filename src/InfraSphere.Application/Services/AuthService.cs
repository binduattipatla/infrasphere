using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Auth;
using InfraSphere.Domain.Constants;
using InfraSphere.Domain.Entities;
using InfraSphere.Domain.Enums;

namespace InfraSphere.Application.Services;

/// <summary>
/// Registration, sign-in, token rotation and password lifecycle.
/// </summary>
/// <remarks>
/// Three rules run through everything here:
/// <list type="bullet">
/// <item>No endpoint reveals whether an email address is registered. Sign-in returns one
/// message for every failure and spends the same time on a missing account as on a wrong
/// password; forgot-password always claims success.</item>
/// <item>Nothing sensitive is stored in a form that a database disclosure could use —
/// passwords are PBKDF2 hashes, refresh and reset tokens are stored as SHA-256 digests.</item>
/// <item>Any credential change rotates the security stamp and revokes outstanding refresh
/// tokens, so a password reset genuinely ends every session rather than only the current one.</item>
/// </list>
/// </remarks>
public sealed class AuthService : IAuthService
{
    private const string GenericCredentialFailure = "The email address or password is incorrect.";

    private readonly IUserRepository _users;
    private readonly IRoleRepository _roles;
    private readonly IRefreshTokenRepository _refreshTokens;
    private readonly IPasswordResetTokenRepository _resetTokens;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IAccessTokenService _accessTokens;
    private readonly ISecureTokenGenerator _secureTokens;
    private readonly IDateTimeProvider _clock;
    private readonly IEmailSender _email;
    private readonly IAuditLogger _audit;
    private readonly IRequestContext _requestContext;
    private readonly AuthOptions _authOptions;
    private readonly JwtOptions _jwtOptions;

    public AuthService(
        IUserRepository users,
        IRoleRepository roles,
        IRefreshTokenRepository refreshTokens,
        IPasswordResetTokenRepository resetTokens,
        IUnitOfWork unitOfWork,
        IPasswordHasher passwordHasher,
        IAccessTokenService accessTokens,
        ISecureTokenGenerator secureTokens,
        IDateTimeProvider clock,
        IEmailSender email,
        IAuditLogger audit,
        IRequestContext requestContext,
        AuthOptions authOptions,
        JwtOptions jwtOptions)
    {
        _users = users;
        _roles = roles;
        _refreshTokens = refreshTokens;
        _resetTokens = resetTokens;
        _unitOfWork = unitOfWork;
        _passwordHasher = passwordHasher;
        _accessTokens = accessTokens;
        _secureTokens = secureTokens;
        _clock = clock;
        _email = email;
        _audit = audit;
        _requestContext = requestContext;
        _authOptions = authOptions;
        _jwtOptions = jwtOptions;
    }

    // -----------------------------------------------------------------
    // Registration
    // -----------------------------------------------------------------

    public async Task<Result<RegisterResponse>> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default)
    {
        if (!_authOptions.SelfRegistrationEnabled)
        {
            return Result<RegisterResponse>.Forbidden(
                ErrorCodes.SelfRegistrationDisabled,
                "Self-registration is turned off. Ask an administrator to create your account.");
        }

        var email = request.Email.Trim();
        var normalizedEmail = Normalize(email);

        var policyFailures = _authOptions.PasswordPolicy.Validate(request.Password, email);
        if (policyFailures.Count > 0)
        {
            return Result<RegisterResponse>.Invalid(
                ErrorCodes.PasswordDoesNotMeetPolicy,
                "The password does not meet the password policy.",
                new Dictionary<string, string[]> { [nameof(request.Password)] = policyFailures.ToArray() });
        }

        if (await _users.EmailExistsAsync(normalizedEmail, cancellationToken))
        {
            // Registration cannot hide that an address is taken — the account could not be
            // created either way. Sign-in and password reset are where enumeration matters,
            // and both are silent.
            return Result<RegisterResponse>.Conflict(
                ErrorCodes.EmailAlreadyInUse,
                "An account already exists for that email address.");
        }

        var now = _clock.UtcNow;
        var requiresConfirmation = _authOptions.RequireEmailConfirmation;

        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = email,
            NormalizedEmail = normalizedEmail,
            EmailConfirmed = !requiresConfirmation,
            PasswordHash = _passwordHasher.Hash(request.Password),
            SecurityStamp = Guid.NewGuid(),
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            PhoneNumber = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim(),
            JobTitle = string.IsNullOrWhiteSpace(request.JobTitle) ? null : request.JobTitle.Trim(),
            Status = requiresConfirmation ? UserStatus.PendingActivation : UserStatus.Active,
            PasswordChangedAtUtc = now
        };

        var defaultRoleName = string.IsNullOrWhiteSpace(_authOptions.DefaultSelfRegistrationRole)
            ? SystemRoles.DefaultSelfRegistrationRole
            : _authOptions.DefaultSelfRegistrationRole;

        var defaultRole = await _roles.FindByNormalizedNameAsync(Normalize(defaultRoleName), cancellationToken);
        if (defaultRole is not null)
        {
            user.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = defaultRole.Id, AssignedAtUtc = now });
        }

        _users.Add(user);

        _audit.Write(new AuditEntry
        {
            EventType = AuditEvents.UserRegistered,
            UserId = user.Id,
            ActorEmail = user.Email,
            EntityType = nameof(User),
            EntityId = user.Id.ToString(),
            Details = new Dictionary<string, object?>
            {
                ["role"] = defaultRole?.Name,
                ["requiresEmailConfirmation"] = requiresConfirmation
            }
        });

        if (requiresConfirmation)
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            return Result<RegisterResponse>.Success(new RegisterResponse
            {
                UserId = user.Id,
                Email = user.Email,
                RequiresEmailConfirmation = true,
                Session = null,
                Message = "Your account has been created. Confirm your email address to sign in."
            });
        }

        // Reload through the repository so the response carries the same role and
        // permission data any later request would see, rather than a hand-assembled guess.
        var session = IssueSession(
            user,
            RoleNamesFor(user, defaultRole),
            await PermissionNamesForRoleAsync(defaultRole, cancellationToken));

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        await _email.SendWelcomeAsync(user.Email, user.FullName, cancellationToken);

        return Result<RegisterResponse>.Success(new RegisterResponse
        {
            UserId = user.Id,
            Email = user.Email,
            RequiresEmailConfirmation = false,
            Session = session.Response,
            Message = "Your account is ready."
        });
    }

    // -----------------------------------------------------------------
    // Sign-in
    // -----------------------------------------------------------------

    public async Task<Result<AuthResponse>> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        var normalizedEmail = Normalize(request.Email);
        var user = await _users.FindByNormalizedEmailWithAuthorizationAsync(normalizedEmail, cancellationToken);
        var now = _clock.UtcNow;

        if (user is null)
        {
            // Spend the same time as a real verification so response latency does not
            // distinguish "no such account" from "wrong password".
            _passwordHasher.SimulateVerification();

            await _audit.WriteImmediatelyAsync(new AuditEntry
            {
                EventType = AuditEvents.LoginFailed,
                ActorEmail = request.Email,
                Succeeded = false,
                Details = new Dictionary<string, object?> { ["reason"] = "unknown_account" }
            }, cancellationToken);

            return Result<AuthResponse>.Unauthorized(ErrorCodes.InvalidCredentials, GenericCredentialFailure);
        }

        if (user.IsLockedOut(now))
        {
            // A locked account answers exactly like a wrong password, whatever was sent.
            // Saying "locked" would confirm the address exists to anyone willing to burn
            // five attempts on it, and checking the password first would turn the lockout
            // into an oracle: an attacker could keep guessing and learn the moment a guess
            // was right. So the password is not checked at all — the time is still spent.
            _passwordHasher.SimulateVerification();

            await _audit.WriteImmediatelyAsync(new AuditEntry
            {
                EventType = AuditEvents.LoginBlocked,
                UserId = user.Id,
                ActorEmail = user.Email,
                Succeeded = false,
                Details = new Dictionary<string, object?> { ["reason"] = "locked_out", ["until"] = user.LockoutEndUtc }
            }, cancellationToken);

            return Result<AuthResponse>.Unauthorized(ErrorCodes.InvalidCredentials, GenericCredentialFailure);
        }

        var verification = _passwordHasher.Verify(user.PasswordHash, request.Password);

        if (verification == PasswordVerificationResult.Failed)
        {
            return await HandleFailedPasswordAsync(user, now, cancellationToken);
        }

        // Account state is checked only after the password is known to be correct.
        // Reporting "this account is suspended" to an anonymous caller would confirm the
        // address exists.
        if (user.Status != UserStatus.Active)
        {
            await _audit.WriteImmediatelyAsync(new AuditEntry
            {
                EventType = AuditEvents.LoginBlocked,
                UserId = user.Id,
                ActorEmail = user.Email,
                Succeeded = false,
                Details = new Dictionary<string, object?> { ["reason"] = user.Status.ToString() }
            }, cancellationToken);

            return user.Status == UserStatus.PendingActivation
                ? Result<AuthResponse>.Unauthorized(ErrorCodes.EmailNotConfirmed, "Confirm your email address before signing in.")
                : Result<AuthResponse>.Unauthorized(ErrorCodes.AccountNotActive, "This account is not active. Contact your administrator.");
        }

        if (_authOptions.RequireEmailConfirmation && !user.EmailConfirmed)
        {
            return Result<AuthResponse>.Unauthorized(ErrorCodes.EmailNotConfirmed, "Confirm your email address before signing in.");
        }

        // The one moment the plaintext is available — upgrade a stale hash while we can.
        if (verification == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = _passwordHasher.Hash(request.Password);
        }

        user.AccessFailedCount = 0;
        user.LockoutEndUtc = null;
        user.LastLoginAtUtc = now;
        user.UpdatedAtUtc = now;

        var session = IssueSession(user, RoleNames(user), PermissionNames(user));

        _audit.Write(new AuditEntry
        {
            EventType = AuditEvents.LoginSucceeded,
            UserId = user.Id,
            ActorEmail = user.Email,
            EntityType = nameof(User),
            EntityId = user.Id.ToString()
        });

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result<AuthResponse>.Success(session.Response);
    }

    private async Task<Result<AuthResponse>> HandleFailedPasswordAsync(User user, DateTime now, CancellationToken cancellationToken)
    {
        user.AccessFailedCount += 1;
        user.UpdatedAtUtc = now;

        var lockedOut = false;
        if (_authOptions.MaxFailedAccessAttempts > 0 && user.AccessFailedCount >= _authOptions.MaxFailedAccessAttempts)
        {
            user.LockoutEndUtc = now.Add(_authOptions.LockoutDuration);
            user.AccessFailedCount = 0;
            lockedOut = true;
        }

        _audit.Write(new AuditEntry
        {
            EventType = lockedOut ? AuditEvents.AccountLockedOut : AuditEvents.LoginFailed,
            UserId = user.Id,
            ActorEmail = user.Email,
            Succeeded = false,
            Details = new Dictionary<string, object?>
            {
                ["reason"] = "bad_password",
                ["failedAttempts"] = user.AccessFailedCount,
                ["lockoutUntil"] = user.LockoutEndUtc
            }
        });

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        // Even after a lockout is applied, the caller is told only that the credentials
        // were wrong. "Your account is now locked" is information an attacker can use.
        return Result<AuthResponse>.Unauthorized(ErrorCodes.InvalidCredentials, GenericCredentialFailure);
    }

    // -----------------------------------------------------------------
    // Token rotation
    // -----------------------------------------------------------------

    public async Task<Result<AuthResponse>> RefreshAsync(RefreshTokenRequest request, CancellationToken cancellationToken = default)
    {
        var hash = _secureTokens.Hash(request.RefreshToken);
        var stored = await _refreshTokens.FindByHashAsync(hash, cancellationToken);
        var now = _clock.UtcNow;

        if (stored is null)
        {
            return Result<AuthResponse>.Unauthorized(ErrorCodes.InvalidRefreshToken, "That refresh token is not valid.");
        }

        if (stored.IsRevoked)
        {
            // A revoked token being presented means the value leaked: the legitimate client
            // already rotated it, so whoever sent this is replaying a copy. There is no way
            // to tell which party is the attacker, so end every session for the user.
            var active = await _refreshTokens.ListActiveForUserAsync(stored.UserId, cancellationToken);
            foreach (var token in active)
            {
                token.Revoke(now, _requestContext.IpAddress, "refresh token reuse detected");
            }

            _audit.Write(new AuditEntry
            {
                EventType = AuditEvents.TokenReuseDetected,
                UserId = stored.UserId,
                Succeeded = false,
                EntityType = nameof(RefreshToken),
                EntityId = stored.Id.ToString(),
                Details = new Dictionary<string, object?> { ["sessionsRevoked"] = active.Count }
            });

            await _unitOfWork.SaveChangesAsync(cancellationToken);

            return Result<AuthResponse>.Unauthorized(
                ErrorCodes.RefreshTokenRevoked,
                "This session has been ended for security reasons. Please sign in again.");
        }

        if (stored.IsExpired(now))
        {
            return Result<AuthResponse>.Unauthorized(ErrorCodes.RefreshTokenExpired, "Your session has expired. Please sign in again.");
        }

        var user = await _users.FindByIdWithAuthorizationAsync(stored.UserId, cancellationToken);
        if (user is null || !user.CanSignIn(now))
        {
            stored.Revoke(now, _requestContext.IpAddress, "account no longer able to sign in");
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            return Result<AuthResponse>.Unauthorized(ErrorCodes.AccountNotActive, "This account is not active. Contact your administrator.");
        }

        var session = IssueSession(user, RoleNames(user), PermissionNames(user));

        // Rotate: the presented token dies here, and the row records what replaced it so a
        // later replay of the old value is recognisable as reuse rather than a stray retry.
        stored.Revoke(now, _requestContext.IpAddress, "rotated", session.RefreshTokenHash);

        _audit.Write(new AuditEntry
        {
            EventType = AuditEvents.TokenRefreshed,
            UserId = user.Id,
            ActorEmail = user.Email,
            EntityType = nameof(RefreshToken),
            EntityId = stored.Id.ToString()
        });

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result<AuthResponse>.Success(session.Response);
    }

    public async Task<Result> LogoutAsync(RefreshTokenRequest request, CancellationToken cancellationToken = default)
    {
        var hash = _secureTokens.Hash(request.RefreshToken);
        var stored = await _refreshTokens.FindByHashAsync(hash, cancellationToken);

        // An unknown or already-dead token still reports success: the caller's intent —
        // "end this session" — is satisfied, and saying otherwise would let an anonymous
        // caller probe which token values exist.
        if (stored is not null && !stored.IsRevoked)
        {
            stored.Revoke(_clock.UtcNow, _requestContext.IpAddress, "signed out");

            _audit.Write(new AuditEntry
            {
                EventType = AuditEvents.LoggedOut,
                UserId = stored.UserId,
                EntityType = nameof(RefreshToken),
                EntityId = stored.Id.ToString()
            });

            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return Result.Success();
    }

    public async Task<Result> LogoutEverywhereAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        var active = await _refreshTokens.ListActiveForUserAsync(userId, cancellationToken);

        foreach (var token in active)
        {
            token.Revoke(now, _requestContext.IpAddress, "signed out of all sessions");
        }

        // Rotating the stamp is what ends the access tokens already issued; revoking the
        // refresh tokens alone would leave them working until they expired.
        var user = await _users.FindByIdAsync(userId, cancellationToken);
        if (user is not null)
        {
            user.SecurityStamp = Guid.NewGuid();
            user.UpdatedAtUtc = now;
        }

        _audit.Write(new AuditEntry
        {
            EventType = AuditEvents.LoggedOut,
            UserId = userId,
            ActorEmail = user?.Email,
            Details = new Dictionary<string, object?> { ["sessionsRevoked"] = active.Count, ["scope"] = "all" }
        });

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    // -----------------------------------------------------------------
    // Password lifecycle
    // -----------------------------------------------------------------

    public async Task<Result<MessageResponse>> ForgotPasswordAsync(ForgotPasswordRequest request, CancellationToken cancellationToken = default)
    {
        // One response for every input. The work below happens or does not, and the caller
        // cannot tell which.
        var neutralResponse = new MessageResponse(
            "If an account exists for that address, a password reset link is on its way.");

        var normalizedEmail = Normalize(request.Email);
        var user = await _users.FindByNormalizedEmailAsync(normalizedEmail, cancellationToken);

        if (user is null || user.Status == UserStatus.Deactivated)
        {
            return Result<MessageResponse>.Success(neutralResponse);
        }

        var now = _clock.UtcNow;
        await _resetTokens.InvalidateOutstandingAsync(user.Id, now, cancellationToken);

        var tokenValue = _secureTokens.CreateToken();
        _resetTokens.Add(new PasswordResetToken
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            TokenHash = _secureTokens.Hash(tokenValue),
            ExpiresAtUtc = now.Add(_authOptions.PasswordResetTokenLifetime),
            CreatedAtUtc = now,
            RequestedByIp = _requestContext.IpAddress
        });

        _audit.Write(new AuditEntry
        {
            EventType = AuditEvents.PasswordResetRequested,
            UserId = user.Id,
            ActorEmail = user.Email,
            EntityType = nameof(User),
            EntityId = user.Id.ToString()
        });

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var resetUrl = BuildResetUrl(tokenValue);
        await _email.SendPasswordResetAsync(
            user.Email,
            user.FullName,
            resetUrl,
            _authOptions.PasswordResetTokenLifetime,
            cancellationToken);

        return Result<MessageResponse>.Success(neutralResponse);
    }

    public async Task<Result<MessageResponse>> ResetPasswordAsync(ResetPasswordRequest request, CancellationToken cancellationToken = default)
    {
        var hash = _secureTokens.Hash(request.Token);
        var stored = await _resetTokens.FindByHashAsync(hash, cancellationToken);
        var now = _clock.UtcNow;

        // Unknown, expired and already-used tokens are all reported identically, so the
        // endpoint cannot be used to learn which token values were ever real.
        if (stored is null || !stored.IsRedeemable(now))
        {
            return Result<MessageResponse>.Invalid(
                ErrorCodes.InvalidResetToken,
                "That password reset link is invalid or has expired. Request a new one.");
        }

        var user = await _users.FindByIdAsync(stored.UserId, cancellationToken);
        if (user is null)
        {
            return Result<MessageResponse>.Invalid(
                ErrorCodes.InvalidResetToken,
                "That password reset link is invalid or has expired. Request a new one.");
        }

        var policyFailures = _authOptions.PasswordPolicy.Validate(request.NewPassword, user.Email);
        if (policyFailures.Count > 0)
        {
            return Result<MessageResponse>.Invalid(
                ErrorCodes.PasswordDoesNotMeetPolicy,
                "The password does not meet the password policy.",
                new Dictionary<string, string[]> { [nameof(request.NewPassword)] = policyFailures.ToArray() });
        }

        if (_passwordHasher.Verify(user.PasswordHash, request.NewPassword) != PasswordVerificationResult.Failed)
        {
            return Result<MessageResponse>.Invalid(
                ErrorCodes.PasswordReused,
                "The new password must be different from your current one.");
        }

        stored.ConsumedAtUtc = now;
        ApplyNewPassword(user, request.NewPassword, now);
        await RevokeAllSessionsAsync(user.Id, now, "password reset", cancellationToken);

        _audit.Write(new AuditEntry
        {
            EventType = AuditEvents.PasswordResetCompleted,
            UserId = user.Id,
            ActorEmail = user.Email,
            EntityType = nameof(User),
            EntityId = user.Id.ToString()
        });

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        await _email.SendPasswordChangedNoticeAsync(user.Email, user.FullName, cancellationToken);

        return Result<MessageResponse>.Success(new MessageResponse(
            "Your password has been reset. Sign in with your new password."));
    }

    public async Task<Result<MessageResponse>> ChangePasswordAsync(Guid userId, ChangePasswordRequest request, CancellationToken cancellationToken = default)
    {
        var user = await _users.FindByIdAsync(userId, cancellationToken);
        if (user is null)
        {
            return Result<MessageResponse>.NotFound(ErrorCodes.UserNotFound, "That user no longer exists.");
        }

        if (_passwordHasher.Verify(user.PasswordHash, request.CurrentPassword) == PasswordVerificationResult.Failed)
        {
            return Result<MessageResponse>.Invalid(
                ErrorCodes.InvalidCredentials,
                "Your current password is incorrect.",
                new Dictionary<string, string[]>
                {
                    [nameof(request.CurrentPassword)] = new[] { "Your current password is incorrect." }
                });
        }

        var policyFailures = _authOptions.PasswordPolicy.Validate(request.NewPassword, user.Email);
        if (policyFailures.Count > 0)
        {
            return Result<MessageResponse>.Invalid(
                ErrorCodes.PasswordDoesNotMeetPolicy,
                "The password does not meet the password policy.",
                new Dictionary<string, string[]> { [nameof(request.NewPassword)] = policyFailures.ToArray() });
        }

        if (string.Equals(request.CurrentPassword, request.NewPassword, StringComparison.Ordinal))
        {
            return Result<MessageResponse>.Invalid(
                ErrorCodes.PasswordReused,
                "The new password must be different from your current one.");
        }

        var now = _clock.UtcNow;
        ApplyNewPassword(user, request.NewPassword, now);
        await RevokeAllSessionsAsync(user.Id, now, "password changed", cancellationToken);

        _audit.Write(new AuditEntry
        {
            EventType = AuditEvents.PasswordChanged,
            UserId = user.Id,
            ActorEmail = user.Email,
            EntityType = nameof(User),
            EntityId = user.Id.ToString()
        });

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        await _email.SendPasswordChangedNoticeAsync(user.Email, user.FullName, cancellationToken);

        return Result<MessageResponse>.Success(new MessageResponse(
            "Your password has been changed. You will need to sign in again on your other devices."));
    }

    public async Task<Result<CurrentUserResponse>> GetCurrentUserAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await _users.FindByIdWithAuthorizationAsync(userId, cancellationToken);
        if (user is null)
        {
            return Result<CurrentUserResponse>.NotFound(ErrorCodes.UserNotFound, "That user no longer exists.");
        }

        return Result<CurrentUserResponse>.Success(MapCurrentUser(user, RoleNames(user), PermissionNames(user)));
    }

    // -----------------------------------------------------------------
    // Helpers
    // -----------------------------------------------------------------

    private sealed record IssuedSession(AuthResponse Response, string RefreshTokenHash);

    /// <summary>
    /// Mints an access token and stages a new refresh token. It does not save: the caller
    /// commits, so issuing a session and the state change that justified it land together.
    /// </summary>
    private IssuedSession IssueSession(User user, IReadOnlyList<string> roles, IReadOnlyList<string> permissions)
    {
        var now = _clock.UtcNow;

        var accessToken = _accessTokens.Create(new AccessTokenDescriptor(
            user.Id,
            user.Email,
            user.FullName,
            user.SecurityStamp,
            user.PrimarySiteId,
            roles,
            permissions));

        var refreshValue = _secureTokens.CreateToken();
        var refreshHash = _secureTokens.Hash(refreshValue);
        var refreshExpiry = now.Add(_jwtOptions.RefreshTokenLifetime);

        _refreshTokens.Add(new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            TokenHash = refreshHash,
            ExpiresAtUtc = refreshExpiry,
            CreatedAtUtc = now,
            CreatedByIp = _requestContext.IpAddress
        });

        var response = new AuthResponse
        {
            TokenType = "Bearer",
            AccessToken = accessToken.Value,
            AccessTokenExpiresAtUtc = accessToken.ExpiresAtUtc,
            RefreshToken = refreshValue,
            RefreshTokenExpiresAtUtc = refreshExpiry,
            User = MapCurrentUser(user, roles, permissions)
        };

        return new IssuedSession(response, refreshHash);
    }

    private static CurrentUserResponse MapCurrentUser(User user, IReadOnlyList<string> roles, IReadOnlyList<string> permissions) =>
        new()
        {
            Id = user.Id,
            Email = user.Email,
            FirstName = user.FirstName,
            LastName = user.LastName,
            FullName = user.FullName,
            JobTitle = user.JobTitle,
            PhoneNumber = user.PhoneNumber,
            PrimarySiteId = user.PrimarySiteId,
            PrimarySiteName = user.PrimarySite?.Name,
            Status = user.Status.ToString(),
            EmailConfirmed = user.EmailConfirmed,
            LastLoginAtUtc = user.LastLoginAtUtc,
            Roles = roles,
            Permissions = permissions
        };

    private void ApplyNewPassword(User user, string newPassword, DateTime now)
    {
        user.PasswordHash = _passwordHasher.Hash(newPassword);
        user.PasswordChangedAtUtc = now;
        // A new stamp invalidates every access token already issued for this user.
        user.SecurityStamp = Guid.NewGuid();
        user.AccessFailedCount = 0;
        user.LockoutEndUtc = null;
        user.UpdatedAtUtc = now;
    }

    private async Task RevokeAllSessionsAsync(Guid userId, DateTime now, string reason, CancellationToken cancellationToken)
    {
        var active = await _refreshTokens.ListActiveForUserAsync(userId, cancellationToken);
        foreach (var token in active)
        {
            token.Revoke(now, _requestContext.IpAddress, reason);
        }
    }

    private string BuildResetUrl(string tokenValue)
    {
        var baseUrl = _authOptions.FrontendBaseUrl.TrimEnd('/');
        return $"{baseUrl}/reset-password?token={Uri.EscapeDataString(tokenValue)}";
    }

    private static IReadOnlyList<string> RoleNames(User user) =>
        user.UserRoles
            .Where(ur => ur.Role is not null)
            .Select(ur => ur.Role.Name)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();

    private static IReadOnlyList<string> PermissionNames(User user) =>
        user.UserRoles
            .Where(ur => ur.Role is not null)
            .SelectMany(ur => ur.Role.RolePermissions)
            .Where(rp => rp.Permission is not null)
            .Select(rp => rp.Permission.Name)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();

    /// <summary>
    /// Role names for a freshly built user whose navigation properties are not loaded yet.
    /// </summary>
    private static IReadOnlyList<string> RoleNamesFor(User user, Role? assignedRole) =>
        assignedRole is null ? Array.Empty<string>() : new[] { assignedRole.Name };

    private async Task<IReadOnlyList<string>> PermissionNamesForRoleAsync(Role? role, CancellationToken cancellationToken)
    {
        if (role is null)
        {
            return Array.Empty<string>();
        }

        var withPermissions = await _roles.FindByIdWithPermissionsAsync(role.Id, cancellationToken);
        if (withPermissions is null)
        {
            return Array.Empty<string>();
        }

        return withPermissions.RolePermissions
            .Where(rp => rp.Permission is not null)
            .Select(rp => rp.Permission.Name)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Upper-invariant normalisation. Every lookup goes through this, which is what makes
    /// sign-in case-insensitive without relying on a case-insensitive database collation.
    /// </summary>
    private static string Normalize(string value) => value.Trim().ToUpperInvariant();
}
