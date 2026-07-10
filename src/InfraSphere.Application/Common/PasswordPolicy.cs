namespace InfraSphere.Application.Common;

/// <summary>
/// The password rules, in one place so the API, the seeder and any future import tool
/// all agree on what "acceptable" means.
/// </summary>
/// <remarks>
/// Deliberately modest: length does far more for strength than character-class rules,
/// and stacking requirements pushes people toward predictable substitutions. The
/// minimum is 12 characters with a small amount of variety, plus a rejection list for
/// the handful of passwords that appear in every breach corpus.
/// </remarks>
public sealed class PasswordPolicy
{
    public int MinimumLength { get; init; } = 12;

    public int MaximumLength { get; init; } = 128;

    public bool RequireUppercase { get; init; } = true;

    public bool RequireLowercase { get; init; } = true;

    public bool RequireDigit { get; init; } = true;

    public bool RequireNonAlphanumeric { get; init; } = true;

    /// <summary>Rejects passwords that contain the local part of the user's own email address.</summary>
    public bool RejectPasswordsContainingEmail { get; init; } = true;

    private static readonly HashSet<string> ObviouslyWeak = new(StringComparer.OrdinalIgnoreCase)
    {
        "password", "passw0rd", "password123", "welcome1", "letmein",
        "qwerty123", "administrator", "changeme", "infrasphere", "iloveyou"
    };

    /// <summary>
    /// Validates a candidate password. Returns every failed rule at once so the user can
    /// fix them in a single attempt rather than being told about them one at a time.
    /// </summary>
    public IReadOnlyList<string> Validate(string? password, string? email = null)
    {
        var failures = new List<string>();

        if (string.IsNullOrWhiteSpace(password))
        {
            failures.Add("Password is required.");
            return failures;
        }

        if (password.Length < MinimumLength)
        {
            failures.Add($"Password must be at least {MinimumLength} characters long.");
        }

        if (password.Length > MaximumLength)
        {
            failures.Add($"Password must be no more than {MaximumLength} characters long.");
        }

        if (RequireUppercase && !password.Any(char.IsUpper))
        {
            failures.Add("Password must contain at least one uppercase letter.");
        }

        if (RequireLowercase && !password.Any(char.IsLower))
        {
            failures.Add("Password must contain at least one lowercase letter.");
        }

        if (RequireDigit && !password.Any(char.IsDigit))
        {
            failures.Add("Password must contain at least one digit.");
        }

        if (RequireNonAlphanumeric && password.All(char.IsLetterOrDigit))
        {
            failures.Add("Password must contain at least one symbol.");
        }

        if (ObviouslyWeak.Any(weak => password.Contains(weak, StringComparison.OrdinalIgnoreCase)))
        {
            failures.Add("Password contains a commonly used word and is too easy to guess.");
        }

        if (RejectPasswordsContainingEmail && !string.IsNullOrWhiteSpace(email))
        {
            var localPart = email.Split('@')[0];
            if (localPart.Length >= 4 && password.Contains(localPart, StringComparison.OrdinalIgnoreCase))
            {
                failures.Add("Password must not contain your email address.");
            }
        }

        return failures;
    }

    public bool IsAcceptable(string? password, string? email = null) => Validate(password, email).Count == 0;
}
