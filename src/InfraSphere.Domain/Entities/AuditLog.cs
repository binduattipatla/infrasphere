namespace InfraSphere.Domain.Entities;

/// <summary>
/// One append-only entry in the platform audit trail.
/// </summary>
/// <remarks>
/// The compliance module reads this table, so nothing in the application updates or
/// deletes a row once it is written. <see cref="ActorEmail"/> is denormalised on
/// purpose: the trail must stay readable after the account is deleted and
/// <see cref="UserId"/> goes null.
/// </remarks>
public class AuditLog
{
    public long Id { get; set; }

    public DateTime OccurredAtUtc { get; set; }

    public Guid? UserId { get; set; }

    public User? User { get; set; }

    /// <summary>Email captured at the time of the event, kept even if the account is later removed.</summary>
    public string? ActorEmail { get; set; }

    /// <summary>Stable event key, e.g. <c>auth.login.succeeded</c>. See <c>Constants.AuditEvents</c>.</summary>
    public string EventType { get; set; } = string.Empty;

    public string? EntityType { get; set; }

    public string? EntityId { get; set; }

    public bool Succeeded { get; set; } = true;

    public string? IpAddress { get; set; }

    public string? UserAgent { get; set; }

    /// <summary>Free-form JSON payload. Must never contain credentials or token values.</summary>
    public string? Details { get; set; }
}
