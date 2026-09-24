namespace InfraSphere.Application.Common;

/// <summary>
/// Authentication behaviour, bound from the <c>Auth</c> section of configuration.
/// </summary>
public sealed class AuthOptions
{
    public const string SectionName = "Auth";

    /// <summary>The httpOnly cookie the refresh token travels in for browsers.</summary>
    public const string RefreshCookieName = "infrasphere_refresh";

    /// <summary>
    /// Whether the refresh token is also returned in the response body. The browser does
    /// not need it — the API sets it as an httpOnly cookie no script can read — so this is
    /// off in production. It stays on for clients with no cookie jar (mobile, scripts,
    /// the integration tests) that keep the token somewhere safer themselves.
    /// </summary>
    public bool ReturnRefreshTokenInBody { get; set; } = true;

    /// <summary>Whether strangers may create their own account. Off for production estates.</summary>
    public bool SelfRegistrationEnabled { get; set; } = true;

    /// <summary>
    /// When set, a self-registered account starts as <c>PendingActivation</c> and no tokens
    /// are issued until the address is confirmed.
    /// </summary>
    public bool RequireEmailConfirmation { get; set; }

    /// <summary>Role granted to a self-registered account. Must exist in the roles table.</summary>
    public string DefaultSelfRegistrationRole { get; set; } = "Requester";

    /// <summary>Consecutive failed sign-ins before the account is locked. Zero disables lockout.</summary>
    public int MaxFailedAccessAttempts { get; set; } = 5;

    /// <summary>How long a lockout lasts. It expires on its own; no administrator action needed.</summary>
    public TimeSpan LockoutDuration { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>Lifetime of a password reset token. Short by design.</summary>
    public TimeSpan PasswordResetTokenLifetime { get; set; } = TimeSpan.FromMinutes(30);

    /// <summary>
    /// Base URL of the frontend, used to build the link in the reset email
    /// (<c>{FrontendBaseUrl}/reset-password?token=...</c>).
    /// </summary>
    public string FrontendBaseUrl { get; set; } = "http://localhost:5173";

    /// <summary>
    /// How long the API trusts a cached security stamp before re-reading it. This is the
    /// real revocation latency: a deactivated account or a changed role keeps working for
    /// up to this long. Zero re-reads on every request.
    /// </summary>
    public TimeSpan SecurityStampCacheDuration { get; set; } = TimeSpan.FromSeconds(30);

    public PasswordPolicy PasswordPolicy { get; set; } = new();
}

/// <summary>
/// Access and refresh token settings, bound from the <c>Jwt</c> section.
/// </summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "InfraSphere";

    public string Audience { get; set; } = "InfraSphere.Api";

    /// <summary>
    /// Signing key. Must be at least 32 bytes for HMAC-SHA256. Supply it from a secret
    /// store or environment variable — never from appsettings.json in a deployed
    /// environment. Startup refuses to run with a short or missing key.
    /// </summary>
    public string SigningKey { get; set; } = string.Empty;

    /// <summary>
    /// Short on purpose. Revocation works by rotating the user's security stamp, which
    /// only takes effect when the current access token expires, so this is the true
    /// upper bound on how long a revoked session survives.
    /// </summary>
    public TimeSpan AccessTokenLifetime { get; set; } = TimeSpan.FromMinutes(15);

    public TimeSpan RefreshTokenLifetime { get; set; } = TimeSpan.FromDays(7);

    /// <summary>Tolerance for clock drift between the API and the token issuer. Keep it small.</summary>
    public TimeSpan ClockSkew { get; set; } = TimeSpan.FromSeconds(30);
}
