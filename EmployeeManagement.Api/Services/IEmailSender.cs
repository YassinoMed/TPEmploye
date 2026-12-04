namespace EmployeeManagement.Api.Services;

/// <summary>
/// An outgoing transactional email.
/// </summary>
public sealed record EmailMessage(
    string To,
    string Subject,
    string Body,
    bool IsHtml = false);

/// <summary>
/// Result of an email delivery attempt. <see cref="OutboxPath"/> is set when the
/// message was written to the file outbox because no SMTP server is configured.
/// </summary>
public sealed record EmailSendResult(
    bool Success,
    string? Error = null,
    string? OutboxPath = null);

public interface IEmailSender
{
    Task<EmailSendResult> SendAsync(
        EmailMessage message,
        CancellationToken cancellationToken = default);
}
