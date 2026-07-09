namespace InfraSphere.Domain.Enums;

/// <summary>
/// Lifecycle state of a user account. Persisted as <c>smallint</c>, so the
/// numeric values are part of the database contract and must not be renumbered.
/// </summary>
public enum UserStatus : short
{
    /// <summary>Created but not yet usable — awaiting email confirmation or administrator approval.</summary>
    PendingActivation = 0,

    /// <summary>Normal, sign-in capable account.</summary>
    Active = 1,

    /// <summary>Temporarily barred by an administrator. Reversible.</summary>
    Suspended = 2,

    /// <summary>Permanently retired, e.g. after an employee leaves. Retained for audit history.</summary>
    Deactivated = 3
}
