namespace InfraSphere.Application.Abstractions;

/// <summary>
/// Sends transactional mail.
/// </summary>
/// <remarks>
/// Sprint 1 ships a console implementation that writes the message to the log, which is
/// enough to exercise the reset flow end to end in development. Swapping in a real
/// provider is a registration change in <c>DependencyInjection.cs</c> and nothing else.
/// </remarks>
public interface IEmailSender
{
    Task SendPasswordResetAsync(string toEmail, string displayName, string resetUrl, TimeSpan validFor, CancellationToken cancellationToken = default);

    Task SendWelcomeAsync(string toEmail, string displayName, CancellationToken cancellationToken = default);

    Task SendPasswordChangedNoticeAsync(string toEmail, string displayName, CancellationToken cancellationToken = default);
}

/// <summary>One entry to append to the audit trail.</summary>
public sealed record AuditEntry
{
    public required string EventType { get; init; }

    public Guid? UserId { get; init; }

    public string? ActorEmail { get; init; }

    public string? EntityType { get; init; }

    public string? EntityId { get; init; }

    public bool Succeeded { get; init; } = true;

    /// <summary>
    /// Extra context, serialised to JSON. Must never contain a password, a token value or
    /// anything else that would turn the audit trail into a credential store.
    /// </summary>
    public IReadOnlyDictionary<string, object?>? Details { get; init; }
}

/// <summary>
/// Appends to the audit trail.
/// </summary>
/// <remarks>
/// Entries are staged alongside the operation they describe and committed by the same
/// <see cref="IUnitOfWork"/>, so a rolled-back change never leaves a log line claiming it
/// happened. The one exception is <see cref="WriteImmediatelyAsync"/>, for failures whose
/// transaction is about to be abandoned — a rejected sign-in still has to be recorded.
/// </remarks>
public interface IAuditLogger
{
    void Write(AuditEntry entry);

    Task WriteImmediatelyAsync(AuditEntry entry, CancellationToken cancellationToken = default);
}
