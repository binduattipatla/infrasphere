namespace InfraSphere.Domain.Entities;

/// <summary>
/// A long-lived credential that buys a fresh access token.
/// </summary>
/// <remarks>
/// Only a SHA-256 hash of the token is stored, so a database disclosure yields nothing
/// usable. Refresh is rotating: redeeming a token revokes it and records the
/// replacement in <see cref="ReplacedByTokenHash"/>. Presenting an already-rotated
/// token therefore signals theft, and the whole descendant chain can be revoked at once.
/// </remarks>
public class RefreshToken
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public User User { get; set; } = null!;

    /// <summary>Base64 SHA-256 of the token value. The value itself is never persisted.</summary>
    public string TokenHash { get; set; } = string.Empty;

    public DateTime ExpiresAtUtc { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public string? CreatedByIp { get; set; }

    public DateTime? RevokedAtUtc { get; set; }

    public string? RevokedByIp { get; set; }

    public string? RevocationReason { get; set; }

    public string? ReplacedByTokenHash { get; set; }

    public bool IsExpired(DateTime utcNow) => utcNow >= ExpiresAtUtc;

    public bool IsRevoked => RevokedAtUtc.HasValue;

    public bool IsActive(DateTime utcNow) => !IsRevoked && !IsExpired(utcNow);

    public void Revoke(DateTime utcNow, string? ip, string reason, string? replacedByTokenHash = null)
    {
        // Preserve the first revocation: re-revoking must not overwrite the reason that
        // originally took the token out of circulation.
        if (IsRevoked)
        {
            return;
        }

        RevokedAtUtc = utcNow;
        RevokedByIp = ip;
        RevocationReason = reason;
        ReplacedByTokenHash = replacedByTokenHash;
    }
}
