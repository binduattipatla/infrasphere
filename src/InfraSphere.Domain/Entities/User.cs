using InfraSphere.Domain.Common;
using InfraSphere.Domain.Enums;

namespace InfraSphere.Domain.Entities;

/// <summary>
/// A person who can sign in to InfraSphere.
/// </summary>
/// <remarks>
/// The plaintext password never reaches this type. <see cref="PasswordHash"/> holds a
/// versioned, self-describing PBKDF2 blob so the work factor can be raised later
/// without invalidating existing accounts.
/// </remarks>
public class User : AuditableEntity
{
    public Guid Id { get; set; }

    /// <summary>Address as the user typed it, preserved for display and outbound mail.</summary>
    public string Email { get; set; } = string.Empty;

    /// <summary>
    /// Upper-invariant form of <see cref="Email"/>. All lookups go through this column,
    /// which is what makes sign-in case-insensitive without a case-insensitive collation.
    /// </summary>
    public string NormalizedEmail { get; set; } = string.Empty;

    public bool EmailConfirmed { get; set; }

    public string PasswordHash { get; set; } = string.Empty;

    /// <summary>
    /// Rotated whenever credentials or role assignments change. It is embedded in every
    /// access token, so rotating it invalidates tokens already in the wild at their next
    /// validation without needing a token blacklist.
    /// </summary>
    public Guid SecurityStamp { get; set; } = Guid.NewGuid();

    public string FirstName { get; set; } = string.Empty;

    public string LastName { get; set; } = string.Empty;

    public string? PhoneNumber { get; set; }

    public string? JobTitle { get; set; }

    /// <summary>HR employee number, when the account maps to an internal employee.</summary>
    public string? EmployeeNumber { get; set; }

    public Guid? PrimarySiteId { get; set; }

    public Site? PrimarySite { get; set; }

    public UserStatus Status { get; set; } = UserStatus.Active;

    public int AccessFailedCount { get; set; }

    public DateTime? LockoutEndUtc { get; set; }

    public DateTime? LastLoginAtUtc { get; set; }

    public DateTime? PasswordChangedAtUtc { get; set; }

    public ICollection<UserRole> UserRoles { get; set; } = new List<UserRole>();

    public ICollection<UserSite> UserSites { get; set; } = new List<UserSite>();

    public ICollection<RefreshToken> RefreshTokens { get; set; } = new List<RefreshToken>();

    public ICollection<PasswordResetToken> PasswordResetTokens { get; set; } = new List<PasswordResetToken>();

    public string FullName => string.Join(' ', new[] { FirstName, LastName }.Where(p => !string.IsNullOrWhiteSpace(p)));

    /// <summary>True while a lockout window from repeated failed sign-ins is still open.</summary>
    public bool IsLockedOut(DateTime utcNow) => LockoutEndUtc.HasValue && LockoutEndUtc.Value > utcNow;

    /// <summary>
    /// The single question sign-in asks. Kept on the entity so the rule cannot drift
    /// between the login endpoint, the refresh endpoint and any future SSO path.
    /// </summary>
    public bool CanSignIn(DateTime utcNow) => Status == UserStatus.Active && !IsLockedOut(utcNow);
}
