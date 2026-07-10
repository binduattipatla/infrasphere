namespace InfraSphere.Application.Abstractions;

/// <summary>Outcome of checking a supplied password against a stored hash.</summary>
public enum PasswordVerificationResult
{
    Failed = 0,

    Success = 1,

    /// <summary>
    /// Correct, but the stored hash uses an older format or a lower work factor. The
    /// caller should re-hash and persist while it has the plaintext in hand — that is the
    /// only moment it ever will.
    /// </summary>
    SuccessRehashNeeded = 2
}

public interface IPasswordHasher
{
    string Hash(string password);

    PasswordVerificationResult Verify(string hashedPassword, string providedPassword);

    /// <summary>
    /// Burns roughly the same time as a real verification without needing a real hash.
    /// Called when no account matched, so that "unknown email" and "wrong password" take
    /// indistinguishable time and the endpoint cannot be used to enumerate accounts.
    /// </summary>
    void SimulateVerification();
}

/// <summary>Everything the access token needs to describe its subject.</summary>
public sealed record AccessTokenDescriptor(
    Guid UserId,
    string Email,
    string FullName,
    Guid SecurityStamp,
    Guid? PrimarySiteId,
    IReadOnlyCollection<string> Roles,
    IReadOnlyCollection<string> Permissions);

public sealed record AccessToken(string Value, DateTime ExpiresAtUtc, string TokenId);

public interface IAccessTokenService
{
    AccessToken Create(AccessTokenDescriptor descriptor);
}

/// <summary>
/// Mints and hashes the opaque tokens used for refresh and password reset.
/// </summary>
/// <remarks>
/// These are high-entropy random strings rather than JWTs: they carry no claims, they
/// must be revocable, and the database is consulted on every use anyway. Only
/// <see cref="Hash"/> output is ever persisted.
/// </remarks>
public interface ISecureTokenGenerator
{
    /// <summary>Creates a URL-safe token with at least 256 bits of entropy.</summary>
    string CreateToken();

    /// <summary>Base64 SHA-256 of the token. Deterministic, so it can be looked up by index.</summary>
    string Hash(string token);
}

/// <summary>
/// The clock, behind an interface so that lockout windows, token expiry and rotation can
/// be tested without waiting for real time to pass.
/// </summary>
public interface IDateTimeProvider
{
    DateTime UtcNow { get; }
}

/// <summary>The caller of the current request, as reconstructed from the access token.</summary>
public interface ICurrentUser
{
    Guid? UserId { get; }

    string? Email { get; }

    bool IsAuthenticated { get; }

    IReadOnlyCollection<string> Permissions { get; }

    IReadOnlyCollection<string> Roles { get; }

    bool HasPermission(string permission);
}

/// <summary>Transport details of the current request, recorded on tokens and audit entries.</summary>
public interface IRequestContext
{
    string? IpAddress { get; }

    string? UserAgent { get; }
}
