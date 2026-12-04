using System.Text.RegularExpressions;

namespace EmployeeManagement.Api.Configuration;

/// <summary>
/// Resolves the mail settings from the configuration.
/// </summary>
/// <remarks>
/// <para>Three conventions are accepted, by order of precedence:</para>
/// <list type="number">
///   <item>the flat deployment aliases: <c>MAIL_MAILER</c>, <c>MAIL_SCHEME</c>,
///   <c>MAIL_HOST</c>, <c>MAIL_PORT</c>, <c>MAIL_USERNAME</c>,
///   <c>MAIL_PASSWORD</c>, <c>MAIL_FROM_ADDRESS</c>, <c>MAIL_FROM_NAME</c>;</item>
///   <item>the canonical <c>Email</c> section: <c>Email:Host</c>, <c>Email:Port</c>, …;</item>
///   <item>the legacy <c>Email:Smtp:*</c> sub-section.</item>
/// </list>
/// <para>
/// The placeholders <c>${VARIABLE}</c> found in the values (typically in
/// <c>MAIL_FROM_NAME</c>) are resolved against the environment and the
/// configuration, so <c>MAIL_FROM_NAME="${APP_NAME}"</c> works with an
/// <c>APP_NAME</c> environment variable.
/// </para>
/// </remarks>
public static class MailConfiguration
{
    public const string MailerAlias = "MAIL_MAILER";
    public const string SchemeAlias = "MAIL_SCHEME";
    public const string HostAlias = "MAIL_HOST";
    public const string PortAlias = "MAIL_PORT";
    public const string UsernameAlias = "MAIL_USERNAME";
    public const string PasswordAlias = "MAIL_PASSWORD";
    public const string FromAddressAlias = "MAIL_FROM_ADDRESS";
    public const string FromNameAlias = "MAIL_FROM_NAME";

    public const string TimeoutAlias = "MAIL_TIMEOUT_SECONDS";

    public const string AllowRevocationCheckFailureAlias = "MAIL_ALLOW_REVOCATION_CHECK_FAILURE";

    private static readonly Regex PlaceholderPattern = new(
        @"\$\{(?<name>[A-Za-z_][A-Za-z0-9_]*)\}",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// Builds the effective settings from the configuration.
    /// </summary>
    public static MailSettings Resolve(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var settings = new MailSettings
        {
            Mailer = Pick(configuration, MailerAlias, "Email:Mailer", null, "smtp"),
            Scheme = ResolveScheme(configuration),
            Host = Pick(configuration, HostAlias, "Email:Host", "Email:Smtp:Host", string.Empty),
            Port = ResolvePort(configuration),
            Username = Pick(configuration, UsernameAlias, "Email:Username", "Email:Smtp:Username", string.Empty),
            Password = Pick(configuration, PasswordAlias, "Email:Password", "Email:Smtp:Password", string.Empty),
            FromAddress = Pick(configuration, FromAddressAlias, "Email:FromAddress", null, "no-reply@employee-management.local"),
            FromName = Pick(configuration, FromNameAlias, "Email:FromName", null, "Employee Management"),
            PublicWebUrl = Pick(configuration, null, "Email:PublicWebUrl", null, "http://localhost:5281"),
            OutboxDirectory = Pick(configuration, null, "Email:OutboxDirectory", null, "logs/outbox"),
            TimeoutSeconds = ResolveTimeout(configuration),
            AllowRevocationCheckFailure = ResolveAllowRevocationCheckFailure(configuration)
        };

        // The placeholders are resolved last: a value may reference a variable
        // that is itself defined by another alias.
        settings.Host = ExpandPlaceholders(settings.Host, configuration);
        settings.Username = ExpandPlaceholders(settings.Username, configuration);
        settings.FromAddress = ExpandPlaceholders(settings.FromAddress, configuration);
        settings.FromName = ExpandPlaceholders(settings.FromName, configuration);

        return settings;
    }

    /// <summary>
    /// Returns the first value that is set, among the alias, the canonical
    /// section key and the legacy sub-section key.
    /// </summary>
    private static string Pick(
        IConfiguration configuration,
        string? aliasKey,
        string sectionKey,
        string? legacyKey,
        string fallback)
    {
        if (aliasKey is not null)
        {
            var alias = Read(configuration, aliasKey);
            if (!string.IsNullOrWhiteSpace(alias))
            {
                return alias;
            }
        }

        var section = Read(configuration, sectionKey);
        if (!string.IsNullOrWhiteSpace(section))
        {
            return section;
        }

        if (legacyKey is not null)
        {
            var legacy = Read(configuration, legacyKey);
            if (!string.IsNullOrWhiteSpace(legacy))
            {
                return legacy;
            }
        }

        return fallback;
    }

    /// <summary>
    /// Resolves the security scheme. The literal value <c>null</c> (or
    /// <c>none</c>) means "no scheme" and is not an error.
    /// </summary>
    private static string? ResolveScheme(IConfiguration configuration)
    {
        var alias = Read(configuration, SchemeAlias);
        if (!string.IsNullOrWhiteSpace(alias))
        {
            return NormalizeScheme(alias);
        }

        var section = Read(configuration, "Email:Scheme");
        if (!string.IsNullOrWhiteSpace(section))
        {
            return NormalizeScheme(section);
        }

        return null;
    }

    private static string? NormalizeScheme(string value)
    {
        var normalized = value.Trim().ToLowerInvariant();

        return normalized is "null" or "none" or "" ? null : normalized;
    }

    private static int ResolvePort(IConfiguration configuration)
    {
        foreach (var key in new[] { PortAlias, "Email:Port", "Email:Smtp:Port" })
        {
            if (int.TryParse(Read(configuration, key), out var port) && port is > 0 and <= 65535)
            {
                return port;
            }
        }

        return 587;
    }

    private static int ResolveTimeout(IConfiguration configuration)
    {
        foreach (var key in new[] { TimeoutAlias, "Email:TimeoutSeconds" })
        {
            if (int.TryParse(Read(configuration, key), out var seconds) && seconds is > 0 and <= 300)
            {
                return seconds;
            }
        }

        return 30;
    }

    private static bool ResolveAllowRevocationCheckFailure(IConfiguration configuration)
    {
        foreach (var key in new[] { AllowRevocationCheckFailureAlias, "Email:AllowRevocationCheckFailure" })
        {
            var value = Read(configuration, key);
            if (value is null)
            {
                continue;
            }

            if (bool.TryParse(value, out var parsed))
            {
                return parsed;
            }

            // A textual value ("oui", "yes", "1") is also accepted.
            return value is "1" or "yes" or "oui" or "on";
        }

        return true;
    }

    /// <summary>
    /// Replaces the <c>${VARIABLE}</c> placeholders by their value in the
    /// environment or in the configuration. An unknown variable is left as is.
    /// </summary>
    private static string ExpandPlaceholders(string value, IConfiguration configuration)
    {
        if (!value.Contains("${", StringComparison.Ordinal))
        {
            return value;
        }

        return PlaceholderPattern.Replace(value, match =>
        {
            var resolved = Read(configuration, match.Groups["name"].Value);
            return string.IsNullOrWhiteSpace(resolved) ? match.Value : resolved;
        });
    }

    private static string? Read(IConfiguration configuration, string key)
    {
        var value = configuration[key];
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
