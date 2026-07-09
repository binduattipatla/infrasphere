namespace InfraSphere.Domain.Entities;

/// <summary>
/// A single-use, time-boxed credential that authorises one password reset.
/// </summary>
/// <remarks>
/// Same hash-at-rest rule as <see cref="RefreshToken"/>. <see cref="ConsumedAtUtc"/> is
/// stamped inside the same transaction that writes the new password hash, so a token
/// cannot be replayed even if two reset requests race.
/// </remarks>
public class PasswordResetToken
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public User User { get; set; } = null!;

    public string TokenHash { get; set; } = string.Empty;

    public DateTime ExpiresAtUtc { get; set; }

    public DateTime? ConsumedAtUtc { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public string? RequestedByIp { get; set; }

    public bool IsRedeemable(DateTime utcNow) => ConsumedAtUtc is null && utcNow < ExpiresAtUtc;
}
