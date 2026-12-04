namespace EmployeeManagement.Api.Configuration;

/// <summary>
/// Transport settings of the transactional email.
/// </summary>
/// <remarks>
/// The values are resolved once at startup by <see cref="MailConfiguration"/>,
/// which accepts three conventions:
/// <list type="bullet">
///   <item>the flat deployment aliases (<c>MAIL_HOST</c>, <c>MAIL_PORT</c>, …);</item>
///   <item>the canonical <c>Email</c> section (<c>Email:Host</c>, <c>Email:Port</c>, …);</item>
///   <item>the legacy <c>Email:Smtp:*</c> sub-section.</item>
/// </list>
/// The password is never stored in a versioned file: it is read from the
/// environment (or from an untracked <c>.env</c> file).
/// </remarks>
public sealed class MailSettings
{
    /// <summary>Name of the configuration section holding these settings.</summary>
    public const string SectionName = "Email";

    /// <summary>
    /// Transport used to deliver the messages. <c>smtp</c> sends them over the
    /// network; any other value keeps the file outbox (the development and
    /// test fallback).
    /// </summary>
    public string Mailer { get; set; } = "smtp";

    /// <summary>
    /// Security scheme advertised by the relay: <c>null</c>, <c>starttls</c> or
    /// <c>smtps</c>. The literal value <c>null</c> means "no implicit TLS".
    /// </summary>
    public string? Scheme { get; set; }

    /// <summary>Host name of the SMTP relay.</summary>
    public string Host { get; set; } = string.Empty;

    /// <summary>Port of the SMTP relay (587 for STARTTLS, 465 for implicit TLS).</summary>
    public int Port { get; set; } = 587;

    /// <summary>User name used to authenticate against the relay.</summary>
    public string Username { get; set; } = string.Empty;

    /// <summary>Password used to authenticate against the relay.</summary>
    public string Password { get; set; } = string.Empty;

    /// <summary>Address the messages are sent from.</summary>
    public string FromAddress { get; set; } = "no-reply@employee-management.local";

    /// <summary>Display name attached to <see cref="FromAddress"/>.</summary>
    public string FromName { get; set; } = "Employee Management";

    /// <summary>Public URL of the Blazor client, used to build the links.</summary>
    public string PublicWebUrl { get; set; } = "http://localhost:5281";

    /// <summary>Directory of the file outbox used when no relay is configured.</summary>
    public string OutboxDirectory { get; set; } = "logs/outbox";

    /// <summary>Maximum duration of a delivery attempt, in seconds.</summary>
    public int TimeoutSeconds { get; set; } = 30;

    /// <summary>
    /// When <c>true</c>, a server certificate whose revocation status could not
    /// be checked is accepted: the CRL/OCSP endpoints of the issuer are often
    /// unreachable, and the chain is then flagged
    /// <c>RevocationStatusUnknown</c> even though the certificate itself is
    /// valid. Every other verification error (revoked certificate, expired
    /// certificate, untrusted root, hostname mismatch) still rejects the
    /// connection.
    /// </summary>
    public bool AllowRevocationCheckFailure { get; set; } = true;

    /// <summary>
    /// <c>true</c> when the messages must be delivered over SMTP. When it is
    /// <c>false</c>, the sender writes them to the file outbox instead.
    /// </summary>
    public bool IsSmtpConfigured =>
        string.Equals(Mailer, "smtp", StringComparison.OrdinalIgnoreCase)
        && !string.IsNullOrWhiteSpace(Host);

    /// <summary>
    /// <c>true</c> when the connection is wrapped in TLS before the greeting
    /// (implicit TLS, usually port 465).
    /// </summary>
    public bool UsesImplicitTls =>
        string.Equals(Scheme, "smtps", StringComparison.OrdinalIgnoreCase)
        || string.Equals(Scheme, "ssl", StringComparison.OrdinalIgnoreCase)
        || Port == 465;

    /// <summary>
    /// <c>true</c> when STARTTLS must be negotiated: the connection starts in
    /// clear text and is upgraded before the credentials are sent.
    /// </summary>
    public bool RequiresStartTls =>
        !UsesImplicitTls
        && (string.Equals(Scheme, "starttls", StringComparison.OrdinalIgnoreCase)
            || Port == 587);
}
