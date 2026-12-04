using System.Text;
using EmployeeManagement.Api.Configuration;

namespace EmployeeManagement.Api.Services;

public sealed class AccountEmailService : IAccountEmailService
{
    private readonly IEmailSender _emailSender;
    private readonly MailSettings _mailSettings;
    private readonly ILogger<AccountEmailService> _logger;

    public AccountEmailService(
        IEmailSender emailSender,
        MailSettings mailSettings,
        ILogger<AccountEmailService> logger)
    {
        _emailSender = emailSender;
        _mailSettings = mailSettings;
        _logger = logger;
    }

    public Task<EmailSendResult> SendEmailVerificationAsync(
        EmployeeManagement.Models.User user,
        string rawToken,
        CancellationToken cancellationToken = default)
    {
        var link = BuildLink("/verify-email", rawToken);
        var body = new StringBuilder()
            .AppendLine($"Hello {user.Username},")
            .AppendLine()
            .AppendLine("Confirm your email address to activate your EmployeeManagement account.")
            .AppendLine()
            .AppendLine(link)
            .AppendLine()
            .AppendLine("This link expires in 24 hours. If you did not create this account, ignore this message.")
            .ToString();

        return SendAsync(
            user,
            "Verify your EmployeeManagement email address",
            body,
            cancellationToken);
    }

    public Task<EmailSendResult> SendPasswordResetAsync(
        EmployeeManagement.Models.User user,
        string rawToken,
        CancellationToken cancellationToken = default)
    {
        var link = BuildLink("/reset-password", rawToken);
        var body = new StringBuilder()
            .AppendLine($"Hello {user.Username},")
            .AppendLine()
            .AppendLine("A password reset was requested for your EmployeeManagement account.")
            .AppendLine()
            .AppendLine(link)
            .AppendLine()
            .AppendLine("This link expires in 30 minutes and can only be used once.")
            .AppendLine("If you did not request a reset, no action is required.")
            .ToString();

        return SendAsync(
            user,
            "Reset your EmployeeManagement password",
            body,
            cancellationToken);
    }

    private async Task<EmailSendResult> SendAsync(
        EmployeeManagement.Models.User user,
        string subject,
        string body,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(user.Email))
        {
            return new EmailSendResult(false, "The user has no email address.");
        }

        var result = await _emailSender.SendAsync(
            new EmailMessage(user.Email, subject, body),
            cancellationToken);

        if (!result.Success)
        {
            _logger.LogWarning(
                "The '{Subject}' email could not be delivered to {Recipient}: {Error}",
                subject,
                user.Email,
                result.Error);
        }

        return result;
    }

    private string BuildLink(string path, string rawToken)
    {
        var baseUrl = _mailSettings.PublicWebUrl;

        return $"{baseUrl.TrimEnd('/')}{path}?token={Uri.EscapeDataString(rawToken)}";
    }
}
