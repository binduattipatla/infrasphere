using System.Text.Json;
using InfraSphere.Application.Abstractions;
using InfraSphere.Domain.Entities;
using InfraSphere.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace InfraSphere.Infrastructure.Services;

/// <summary>The real clock. Always UTC — local time never enters the domain.</summary>
public sealed class SystemDateTimeProvider : IDateTimeProvider
{
    public DateTime UtcNow => DateTime.UtcNow;
}

/// <summary>
/// Writes audit entries.
/// </summary>
/// <remarks>
/// <see cref="Write"/> stages the entry on the request's DbContext so it commits with the
/// operation it describes — a rolled-back change never leaves a log line claiming it
/// happened.
/// <para>
/// <see cref="WriteImmediatelyAsync"/> is for the opposite case: a rejected sign-in must
/// be recorded even though nothing else about the request will be saved. It uses its own
/// short-lived DbContext rather than the request's, so it cannot accidentally commit
/// whatever else happens to be pending on the shared one.
/// </para>
/// </remarks>
public sealed class AuditLogger : IAuditLogger
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };

    private readonly InfraSphereDbContext _db;
    private readonly DbContextOptions<InfraSphereDbContext> _dbOptions;
    private readonly IRequestContext _requestContext;
    private readonly IDateTimeProvider _clock;
    private readonly ILogger<AuditLogger> _logger;

    public AuditLogger(
        InfraSphereDbContext db,
        DbContextOptions<InfraSphereDbContext> dbOptions,
        IRequestContext requestContext,
        IDateTimeProvider clock,
        ILogger<AuditLogger> logger)
    {
        _db = db;
        _dbOptions = dbOptions;
        _requestContext = requestContext;
        _clock = clock;
        _logger = logger;
    }

    public void Write(AuditEntry entry) => _db.AuditLogs.Add(ToEntity(entry));

    public async Task WriteImmediatelyAsync(AuditEntry entry, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var context = new InfraSphereDbContext(_dbOptions, _clock);
            context.AuditLogs.Add(ToEntity(entry));
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            // An audit write must never turn a handled sign-in failure into a 500. Log it
            // and let the original response stand; the gap is visible in the application
            // log, which is itself monitored.
            _logger.LogError(ex, "Failed to write audit entry {EventType} immediately.", entry.EventType);
        }
    }

    private AuditLog ToEntity(AuditEntry entry) => new()
    {
        OccurredAtUtc = _clock.UtcNow,
        UserId = entry.UserId,
        ActorEmail = entry.ActorEmail,
        EventType = entry.EventType,
        EntityType = entry.EntityType,
        EntityId = entry.EntityId,
        Succeeded = entry.Succeeded,
        IpAddress = Truncate(_requestContext.IpAddress, 64),
        UserAgent = Truncate(_requestContext.UserAgent, 400),
        Details = entry.Details is null ? null : JsonSerializer.Serialize(entry.Details, JsonOptions)
    };

    /// <summary>
    /// Trims to the column width. A hostile client can send a 10KB User-Agent, and losing
    /// the tail of it is better than losing the whole audit entry to a length violation.
    /// </summary>
    private static string? Truncate(string? value, int maxLength) =>
        value is null || value.Length <= maxLength ? value : value[..maxLength];
}

/// <summary>
/// Development email sender: writes the message to the application log instead of
/// sending it.
/// </summary>
/// <remarks>
/// This is enough to exercise the whole reset flow locally — the link is right there in
/// the console. It is the default registration in <c>DependencyInjection</c> and is a
/// placeholder, not a mail transport: before this reaches a real environment, register an
/// <see cref="IEmailSender"/> backed by an actual provider in its place. Nothing here
/// leaves the process, so a reset link written by this class reaches whoever can read the
/// application log and no one else.
/// </remarks>
public sealed class ConsoleEmailSender : IEmailSender
{
    private readonly ILogger<ConsoleEmailSender> _logger;

    public ConsoleEmailSender(ILogger<ConsoleEmailSender> logger) => _logger = logger;

    public Task SendPasswordResetAsync(string toEmail, string displayName, string resetUrl, TimeSpan validFor, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation(
            "[email:password-reset] to={Recipient} name={Name} validFor={ValidForMinutes}min link={ResetUrl}",
            toEmail,
            displayName,
            (int)validFor.TotalMinutes,
            resetUrl);

        return Task.CompletedTask;
    }

    public Task SendWelcomeAsync(string toEmail, string displayName, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("[email:welcome] to={Recipient} name={Name}", toEmail, displayName);
        return Task.CompletedTask;
    }

    public Task SendPasswordChangedNoticeAsync(string toEmail, string displayName, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("[email:password-changed] to={Recipient} name={Name}", toEmail, displayName);
        return Task.CompletedTask;
    }
}
