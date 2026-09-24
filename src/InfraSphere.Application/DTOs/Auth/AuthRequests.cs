using System.ComponentModel.DataAnnotations;

namespace InfraSphere.Application.DTOs.Auth;

/// <summary>
/// Request payloads for the authentication endpoints.
/// </summary>
/// <remarks>
/// The annotations here cover shape only — required, length, format — and are enforced
/// automatically by <c>[ApiController]</c> before a request reaches a service. Rules that
/// need data or configuration (is this email taken? does this password meet the estate's
/// policy?) live in <c>AuthService</c>, because a DTO cannot answer them.
/// </remarks>
public sealed record RegisterRequest
{
    [Required, EmailAddress, StringLength(256)]
    public string Email { get; init; } = string.Empty;

    [Required, StringLength(128, MinimumLength = 12)]
    public string Password { get; init; } = string.Empty;

    [Required, Compare(nameof(Password), ErrorMessage = "The passwords do not match.")]
    public string ConfirmPassword { get; init; } = string.Empty;

    [Required, StringLength(100, MinimumLength = 1)]
    public string FirstName { get; init; } = string.Empty;

    [Required, StringLength(100, MinimumLength = 1)]
    public string LastName { get; init; } = string.Empty;

    [Phone, StringLength(32)]
    public string? PhoneNumber { get; init; }

    [StringLength(150)]
    public string? JobTitle { get; init; }
}

public sealed record LoginRequest
{
    [Required, EmailAddress, StringLength(256)]
    public string Email { get; init; } = string.Empty;

    [Required, StringLength(128)]
    public string Password { get; init; } = string.Empty;
}

/// <summary>
/// The refresh token, in the body. A browser sends nothing here and the API reads the
/// httpOnly cookie instead; a token in the body wins over the cookie.
/// </summary>
public sealed record RefreshTokenRequest
{
    [StringLength(512)]
    public string RefreshToken { get; init; } = string.Empty;
}

public sealed record ForgotPasswordRequest
{
    [Required, EmailAddress, StringLength(256)]
    public string Email { get; init; } = string.Empty;
}

public sealed record ResetPasswordRequest
{
    [Required, StringLength(512)]
    public string Token { get; init; } = string.Empty;

    [Required, StringLength(128, MinimumLength = 12)]
    public string NewPassword { get; init; } = string.Empty;

    [Required, Compare(nameof(NewPassword), ErrorMessage = "The passwords do not match.")]
    public string ConfirmPassword { get; init; } = string.Empty;
}

public sealed record ChangePasswordRequest
{
    [Required, StringLength(128)]
    public string CurrentPassword { get; init; } = string.Empty;

    [Required, StringLength(128, MinimumLength = 12)]
    public string NewPassword { get; init; } = string.Empty;

    [Required, Compare(nameof(NewPassword), ErrorMessage = "The passwords do not match.")]
    public string ConfirmPassword { get; init; } = string.Empty;
}
