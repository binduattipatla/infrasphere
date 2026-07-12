using InfraSphere.Application.Abstractions;
using InfraSphere.Application.DTOs.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace InfraSphere.Api.Controllers;

/// <summary>
/// Registration, sign-in, token rotation and password management.
/// </summary>
/// <remarks>
/// Each action states its own requirement. <c>[AllowAnonymous]</c> must not go on the
/// class: it wins over an action's <c>[Authorize]</c>, so the endpoints that need a
/// session would let an anonymous caller straight through to code that assumes a user.
/// </remarks>
public sealed class AuthController : ApiControllerBase
{
    private readonly IAuthService _authService;

    public AuthController(IAuthService authService) => _authService = authService;

    /// <summary>Creates an account and, unless email confirmation is required, signs the user in.</summary>
    [HttpPost("register")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(RegisterResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Register([FromBody] RegisterRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _authService.RegisterAsync(request, cancellationToken));

    /// <summary>Exchanges an email and password for an access token and a refresh token.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _authService.LoginAsync(request, cancellationToken));

    /// <summary>
    /// Exchanges a refresh token for a new pair. The presented token is consumed, so the
    /// client must store what comes back and discard what it sent.
    /// </summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Refresh([FromBody] RefreshTokenRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _authService.RefreshAsync(request, cancellationToken));

    /// <summary>
    /// Ends the session the refresh token belongs to. Reports success even for an unknown
    /// token, so it cannot be used to probe which token values exist.
    /// </summary>
    [HttpPost("logout")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout([FromBody] RefreshTokenRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _authService.LogoutAsync(request, cancellationToken));

    /// <summary>Revokes every refresh token the signed-in user holds and invalidates their access tokens.</summary>
    [HttpPost("logout-everywhere")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> LogoutEverywhere(CancellationToken cancellationToken)
        => ToActionResult(await _authService.LogoutEverywhereAsync(RequireCurrentUserId(), cancellationToken));

    /// <summary>
    /// Starts a password reset. Always returns the same message whether or not the address
    /// is registered.
    /// </summary>
    [HttpPost("forgot-password")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(MessageResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _authService.ForgotPasswordAsync(request, cancellationToken));

    /// <summary>Completes a password reset and ends every existing session for that user.</summary>
    [HttpPost("reset-password")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(MessageResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _authService.ResetPasswordAsync(request, cancellationToken));

    /// <summary>Changes the signed-in user's own password.</summary>
    [HttpPost("change-password")]
    [Authorize]
    [ProducesResponseType(typeof(MessageResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request, CancellationToken cancellationToken)
        => ToActionResult(await _authService.ChangePasswordAsync(RequireCurrentUserId(), request, cancellationToken));

    /// <summary>
    /// The signed-in user's profile, roles and effective permissions. The frontend calls
    /// this on load to rebuild its shell from a stored token.
    /// </summary>
    [HttpGet("me")]
    [Authorize]
    [ProducesResponseType(typeof(CurrentUserResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Me(CancellationToken cancellationToken)
        => ToActionResult(await _authService.GetCurrentUserAsync(RequireCurrentUserId(), cancellationToken));
}
