using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using EmployeeManagement.Api.Configuration;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace EmployeeManagement.Api.Services;

/// <summary>
/// Sends the transactional email through the configured SMTP relay.
/// </summary>
/// <remarks>
/// When no relay is configured (no host, or <c>Mailer</c> is not <c>smtp</c>),
/// the message is written to a file outbox so the registration and password
/// reset flows remain fully testable without an email server.
/// </remarks>
public sealed class EmailSender : IEmailSender
{
    private readonly MailSettings _settings;
    private readonly IHostEnvironment _environment;
    private readonly ILogger<EmailSender> _logger;

    public EmailSender(
        MailSettings settings,
        IHostEnvironment environment,
        ILogger<EmailSender> logger)
    {
        _settings = settings;
        _environment = environment;
        _logger = logger;
    }

    public async Task<EmailSendResult> SendAsync(
        EmailMessage message,
        CancellationToken cancellationToken = default)
    {
        if (!_settings.IsSmtpConfigured)
        {
            return await WriteToOutboxAsync(message, cancellationToken);
        }

        return await SendWithSmtpAsync(message, cancellationToken);
    }

    private async Task<EmailSendResult> SendWithSmtpAsync(
        EmailMessage message,
        CancellationToken cancellationToken)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(_settings.TimeoutSeconds));

            using var client = new SmtpClient();

            if (_settings.AllowRevocationCheckFailure)
            {
                client.ServerCertificateValidationCallback = AcceptServerCertificate;
            }

            await client.ConnectAsync(
                _settings.Host,
                _settings.Port,
                ResolveSecureSocketOptions(),
                timeout.Token);

            if (!string.IsNullOrWhiteSpace(_settings.Username))
            {
                await client.AuthenticateAsync(
                    _settings.Username,
                    _settings.Password,
                    timeout.Token);
            }

            var mimeMessage = BuildMimeMessage(message);

            await client.SendAsync(mimeMessage, timeout.Token);
            await client.DisconnectAsync(true, timeout.Token);

            _logger.LogInformation(
                "The '{Subject}' email was sent to {Recipient} through {Host}:{Port}.",
                message.Subject,
                message.To,
                _settings.Host,
                _settings.Port);

            return new EmailSendResult(true);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(
                "The '{Subject}' email to {Recipient} timed out after {Timeout} seconds.",
                message.Subject,
                message.To,
                _settings.TimeoutSeconds);

            return new EmailSendResult(
                false,
                $"The SMTP relay did not answer within {_settings.TimeoutSeconds} seconds.");
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Could not send the '{Subject}' email to {Recipient}.",
                message.Subject,
                message.To);

            return new EmailSendResult(false, ex.Message);
        }
    }

    /// <summary>
    /// Validates the certificate of the SMTP relay.
    /// </summary>
    /// <remarks>
    /// The revocation information of the issuer is not always reachable: the
    /// CRL/OCSP endpoints are frequently blocked, and the chain is then flagged
    /// <see cref="X509ChainStatusFlags.RevocationStatusUnknown"/>. That flag
    /// does not prove that the certificate is faulty, it only means that the
    /// revocation could not be checked, so it is ignored. Every other error
    /// (revoked certificate, expired certificate, untrusted root, hostname
    /// mismatch) still rejects the connection.
    /// </remarks>
    private static bool AcceptServerCertificate(
        object sender,
        X509Certificate? certificate,
        X509Chain? chain,
        SslPolicyErrors errors)
    {
        if (errors == SslPolicyErrors.None)
        {
            return true;
        }

        // A name mismatch is never acceptable.
        if (errors != SslPolicyErrors.RemoteCertificateChainErrors || chain is null)
        {
            return false;
        }

        const X509ChainStatusFlags softFailures =
            X509ChainStatusFlags.RevocationStatusUnknown |
            X509ChainStatusFlags.OfflineRevocation;

        if (chain.ChainStatus.Length == 0)
        {
            return false;
        }

        return chain.ChainStatus.All(status =>
            (status.Status & ~softFailures) == X509ChainStatusFlags.NoError);
    }

    /// <summary>
    /// Chooses the TLS negotiation from the scheme and the port.
    /// </summary>
    private SecureSocketOptions ResolveSecureSocketOptions()    {
        if (_settings.UsesImplicitTls)
        {
            // The connection is encrypted before the greeting (port 465).
            return SecureSocketOptions.SslOnConnect;
        }

        if (_settings.RequiresStartTls)
        {
            // The connection starts in clear text and is upgraded before the
            // credentials are sent (port 587).
            return SecureSocketOptions.StartTls;
        }

        // Opportunistic: the relay is upgraded when it advertises STARTTLS.
        return SecureSocketOptions.Auto;
    }

    private MimeMessage BuildMimeMessage(EmailMessage message)
    {
        var mimeMessage = new MimeMessage();
        mimeMessage.From.Add(new MailboxAddress(_settings.FromName, _settings.FromAddress));
        mimeMessage.To.Add(MailboxAddress.Parse(message.To));
        mimeMessage.Subject = message.Subject;

        if (message.IsHtml)
        {
            mimeMessage.Body = new BodyBuilder { HtmlBody = message.Body }.ToMessageBody();
        }
        else
        {
            mimeMessage.Body = new TextPart("plain") { Text = message.Body };
        }

        return mimeMessage;
    }

    private async Task<EmailSendResult> WriteToOutboxAsync(
        EmailMessage message,
        CancellationToken cancellationToken)
    {
        try
        {
            var outbox = _settings.OutboxDirectory;
            if (!Path.IsPathRooted(outbox))
            {
                outbox = Path.Combine(_environment.ContentRootPath, outbox);
            }

            Directory.CreateDirectory(outbox);

            var safeSubject = string.Concat(message.Subject.Select(c =>
                Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
            var fileName = $"{DateTime.UtcNow:yyyyMMdd_HHmmss_fff}_{safeSubject}_{Guid.NewGuid():N}.txt";
            var path = Path.Combine(outbox, fileName);

            var content = new StringBuilder()
                .AppendLine($"From: {_settings.FromAddress}")
                .AppendLine($"To: {message.To}")
                .AppendLine($"Subject: {message.Subject}")
                .AppendLine($"Date: {DateTime.UtcNow:O}")
                .AppendLine()
                .AppendLine(message.Body)
                .ToString();

            await File.WriteAllTextAsync(path, content, Encoding.UTF8, cancellationToken);
            _logger.LogInformation(
                "No SMTP relay configured. The '{Subject}' email was written to the outbox at {OutboxPath}.",
                message.Subject,
                path);

            return new EmailSendResult(true, OutboxPath: path);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not write the '{Subject}' email to the outbox.", message.Subject);
            return new EmailSendResult(false, ex.Message);
        }
    }
}
