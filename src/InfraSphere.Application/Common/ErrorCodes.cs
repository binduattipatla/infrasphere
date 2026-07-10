namespace InfraSphere.Application.Common;

/// <summary>
/// Machine-readable failure codes returned in the <c>code</c> field of every error
/// response. The frontend switches on these; the accompanying message is for humans and
/// may be reworded freely, so nothing should ever parse it.
/// </summary>
public static class ErrorCodes
{
    // Authentication
    public const string InvalidCredentials = "auth.invalid_credentials";
    /// <summary>
    /// Reserved. Sign-in never returns it — a locked account answers with
    /// <see cref="InvalidCredentials"/> so the lockout reveals nothing — but the code stays
    /// defined for an authenticated surface that may one day need to report the state.
    /// </summary>
    public const string AccountLockedOut = "auth.account_locked_out";
    public const string AccountNotActive = "auth.account_not_active";
    public const string EmailNotConfirmed = "auth.email_not_confirmed";
    public const string InvalidRefreshToken = "auth.invalid_refresh_token";
    public const string RefreshTokenExpired = "auth.refresh_token_expired";
    public const string RefreshTokenRevoked = "auth.refresh_token_revoked";
    public const string InvalidResetToken = "auth.invalid_reset_token";
    public const string SelfRegistrationDisabled = "auth.self_registration_disabled";

    public const string Unauthenticated = "auth.unauthenticated";
    public const string PermissionDenied = "auth.forbidden";

    // Validation
    public const string InvalidRequest = "validation.invalid_request";
    public const string EmailAlreadyInUse = "validation.email_already_in_use";
    public const string EmployeeNumberAlreadyInUse = "validation.employee_number_already_in_use";
    public const string PasswordDoesNotMeetPolicy = "validation.password_policy";
    public const string PasswordReused = "validation.password_reused";
    public const string UnknownPermission = "validation.unknown_permission";
    public const string RoleNameAlreadyInUse = "validation.role_name_already_in_use";

    // Resources
    public const string UserNotFound = "user.not_found";
    public const string RoleNotFound = "role.not_found";
    public const string SiteNotFound = "site.not_found";

    // Rules
    public const string SystemRoleImmutable = "role.system_role_immutable";
    public const string RoleInUse = "role.in_use";
    public const string CannotModifySelf = "user.cannot_modify_self";
    public const string LastAdministrator = "user.last_administrator";

    // Request-level failures raised by the HTTP pipeline rather than by a service
    public const string RouteNotFound = "request.not_found";
    public const string MethodNotAllowed = "request.method_not_allowed";
    public const string UnsupportedMediaType = "request.unsupported_media_type";
    public const string PayloadTooLarge = "request.payload_too_large";
    public const string BadRequest = "request.bad_request";
    public const string RequestFailed = "request.failed";

    // Faults
    public const string UniqueViolation = "conflict.unique_violation";
    public const string ForeignKeyViolation = "conflict.foreign_key_violation";
    public const string ConstraintViolation = "conflict.constraint_violation";
    public const string ConcurrentUpdate = "conflict.concurrent_update";
    public const string DatabaseUnavailable = "dependency.database_unavailable";
    public const string DependencyTimeout = "dependency.timeout";
    public const string UnexpectedError = "server.unexpected_error";
}
