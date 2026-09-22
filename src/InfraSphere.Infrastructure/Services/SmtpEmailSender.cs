using System.Net;
using System.Net.Mail;
using InfraSphere.Application.Abstractions;
using Microsoft.Extensions.Logging;

namespace InfraSphere.Infrastructure.Services;

/// <summary>Email settings, bound from the <c>Email</c> configuration section.</summary>
public sealed class EmailOptions
{
    public const string SectionName = "Email";

    /// <summary><c>Console</c> (writes to the log; the default) or <c>Smtp</c>.</summary>
    public string Provider { get; set; } = "Console";

    public string FromAddress { get; set; } = "no-reply@infrasphere.local";

    public string FromName { get; set; } = "InfraSphere";

    public SmtpSettings Smtp { get; set; } = new();

    public sealed class SmtpSettings
    {
        public string Host { get; set; } = "localhost";

        /// <summary>1025 is Mailpit, from <c>docker compose</c>. 587 with TLS for a real relay.</summary>
        public int Port { get; set; } = 1025;

        public bool EnableSsl { get; set; }

        /// <summary>Leave empty for a relay that does not authenticate.</summary>
        public string? Username { get; set; }

        /// <summary>Supply from a secret store or <c>InfraSphere_Email__Smtp__Password</c>, never a checked-in file.</summary>
        public string? Password { get; set; }

        public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);
    }

    public bool UsesSmtp => string.Equals(Provider, "Smtp", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Sends transactional mail through an SMTP relay — Mailpit locally, the organisation's
/// relay or a provider's SMTP endpoint in production.
/// </summary>
/// <remarks>
/// A send that fails is logged and swallowed. Every caller is a flow — forgot-password,
/// registration — whose answer to the user must not depend on whether the mail server was
/// up, and whose response must not reveal whether a message was sent at all.
/// </remarks>
public sealed class SmtpEmailSender : IEmailSender
{
    private readonly EmailOptions _options;
    private readonly ILogger<SmtpEmailSender> _logger;

    public SmtpEmailSender(EmailOptions options, ILogger<SmtpEmailSender> logger)
    {
        _options = options;
        _logger = logger;
    }

    public Task SendPasswordResetAsync(string toEmail, string displayName, string resetUrl, TimeSpan validFor, CancellationToken cancellationToken = default) =>
        SendAsync(
            toEmail,
            "Reset your InfraSphere password",
            $"""
             Hello {displayName},

             Someone asked to reset the password for your InfraSphere account. If it was you, open this link within {(int)validFor.TotalMinutes} minutes:

             {resetUrl}

             If it was not you, ignore this message — your password has not changed.
             """,
            "password-reset",
            cancellationToken);

    public Task SendWelcomeAsync(string toEmail, string displayName, CancellationToken cancellationToken = default) =>
        SendAsync(
            toEmail,
            "Welcome to InfraSphere",
            $"""
             Hello {displayName},

             Your InfraSphere account is ready. Sign in with this email address to report problems and follow their progress.
             """,
            "welcome",
            cancellationToken);

    public Task SendPasswordChangedNoticeAsync(string toEmail, string displayName, CancellationToken cancellationToken = default) =>
        SendAsync(
            toEmail,
            "Your InfraSphere password was changed",
            $"""
             Hello {displayName},

             The password for your InfraSphere account was just changed, and every other session was signed out.

             If this was not you, reset your password straight away and tell your administrator.
             """,
            "password-changed",
            cancellationToken);

    private async Task SendAsync(string toEmail, string subject, string body, string kind, CancellationToken cancellationToken)
    {
        var smtp = _options.Smtp;

        using var message = new MailMessage
        {
            From = new MailAddress(_options.FromAddress, _options.FromName),
            Subject = subject,
            Body = body,
            IsBodyHtml = false
        };
        message.To.Add(toEmail);

        using var client = new SmtpClient(smtp.Host, smtp.Port)
        {
            EnableSsl = smtp.EnableSsl,
            DeliveryMethod = SmtpDeliveryMethod.Network,
            Timeout = (int)smtp.Timeout.TotalMilliseconds
        };

        if (!string.IsNullOrEmpty(smtp.Username))
        {
            client.Credentials = new NetworkCredential(smtp.Username, smtp.Password);
        }

        try
        {
            await client.SendMailAsync(message, cancellationToken);
            // The recipient is logged; the body never is — it carries reset links.
            _logger.LogInformation("Sent {Kind} email to {Recipient}", kind, toEmail);
        }
        catch (Exception exception) when (exception is SmtpException or InvalidOperationException or IOException)
        {
            _logger.LogError(exception, "Could not send {Kind} email to {Recipient} via {Host}:{Port}", kind, toEmail, smtp.Host, smtp.Port);
        }
    }
}
