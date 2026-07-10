namespace InfraSphere.Application.DTOs.Auth;

/// <summary>
/// A completed sign-in: the tokens plus everything the frontend needs to render the
/// shell without a second round trip.
/// </summary>
public sealed record AuthResponse
{
    public string TokenType { get; init; } = "Bearer";

    public string AccessToken { get; init; } = string.Empty;

    public DateTime AccessTokenExpiresAtUtc { get; init; }

    /// <summary>
    /// Opaque, single-use, and rotated on every refresh. Store it where a script on the
    /// page cannot read it — an httpOnly cookie in a browser, the keychain on mobile.
    /// </summary>
    public string RefreshToken { get; init; } = string.Empty;

    public DateTime RefreshTokenExpiresAtUtc { get; init; }

    public CurrentUserResponse User { get; init; } = new();
}

/// <summary>
/// The signed-in user's identity and effective authority.
/// </summary>
/// <remarks>
/// <see cref="Permissions"/> is the flattened union across the user's roles. The frontend
/// uses it to decide what to render; the API re-checks every one of them server-side, so
/// tampering with this list in the browser buys nothing.
/// </remarks>
public sealed record CurrentUserResponse
{
    public Guid Id { get; init; }

    public string Email { get; init; } = string.Empty;

    public string FirstName { get; init; } = string.Empty;

    public string LastName { get; init; } = string.Empty;

    public string FullName { get; init; } = string.Empty;

    public string? JobTitle { get; init; }

    public string? PhoneNumber { get; init; }

    public Guid? PrimarySiteId { get; init; }

    public string? PrimarySiteName { get; init; }

    public string Status { get; init; } = string.Empty;

    public bool EmailConfirmed { get; init; }

    public DateTime? LastLoginAtUtc { get; init; }

    public IReadOnlyList<string> Roles { get; init; } = Array.Empty<string>();

    public IReadOnlyList<string> Permissions { get; init; } = Array.Empty<string>();
}

/// <summary>
/// Result of registering.
/// </summary>
/// <remarks>
/// Registration has two legitimate endings, so it returns one shape covering both rather
/// than two shapes the client has to guess between. When
/// <c>Auth:RequireEmailConfirmation</c> is off the caller is signed straight in and
/// <see cref="Session"/> is populated; when it is on, the account exists but is dormant
/// and <see cref="Session"/> is null. <see cref="RequiresEmailConfirmation"/> is the flag
/// to branch on.
/// </remarks>
public sealed record RegisterResponse
{
    public Guid UserId { get; init; }

    public string Email { get; init; } = string.Empty;

    public bool RequiresEmailConfirmation { get; init; }

    /// <summary>Populated only when the account is immediately usable.</summary>
    public AuthResponse? Session { get; init; }

    public string Message { get; init; } = string.Empty;
}

/// <summary>
/// Returned by both forgot-password and reset-password.
/// </summary>
/// <remarks>
/// Forgot-password returns this same body whether or not the address exists. Telling a
/// caller "no such account" would turn the endpoint into a free membership oracle.
/// </remarks>
public sealed record MessageResponse
{
    public MessageResponse()
    {
    }

    public MessageResponse(string message) => Message = message;

    public string Message { get; init; } = string.Empty;
}
