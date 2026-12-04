using EmployeeManagement.Api.Configuration;
using EmployeeManagement.Api.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace EmployeeManagement.Tests;

/// <summary>
/// Covers the resolution of the mail settings: the flat deployment aliases
/// (<c>MAIL_*</c>), the canonical <c>Email</c> section, the legacy
/// <c>Email:Smtp:*</c> sub-section, the <c>${VARIABLE}</c> placeholders and the
/// TLS negotiation.
/// </summary>
public class MailConfigurationTests
{
    // ------------------------------------------------------ flat aliases

    [Fact]
    public void Resolve_ReadsTheFlatDeploymentAliases()
    {
        var configuration = Build(new Dictionary<string, string?>
        {
            ["MAIL_MAILER"] = "smtp",
            ["MAIL_SCHEME"] = "null",
            ["MAIL_HOST"] = "smtp.gmail.com",
            ["MAIL_PORT"] = "587",
            ["MAIL_USERNAME"] = "usermyb@gmail.com",
            ["MAIL_PASSWORD"] = "app-password",
            ["MAIL_FROM_ADDRESS"] = "usermyb@gmail.com",
            ["MAIL_FROM_NAME"] = "Employee Management"
        });

        var settings = MailConfiguration.Resolve(configuration);

        Assert.Equal("smtp", settings.Mailer);
        Assert.Null(settings.Scheme);
        Assert.Equal("smtp.gmail.com", settings.Host);
        Assert.Equal(587, settings.Port);
        Assert.Equal("usermyb@gmail.com", settings.Username);
        Assert.Equal("app-password", settings.Password);
        Assert.Equal("usermyb@gmail.com", settings.FromAddress);
        Assert.Equal("Employee Management", settings.FromName);
        Assert.True(settings.IsSmtpConfigured);
    }

    [Fact]
    public void Resolve_PrefersTheFlatAliasesOverTheEmailSection()
    {
        var configuration = Build(new Dictionary<string, string?>
        {
            ["Email:Host"] = "relay.example.org",
            ["Email:Port"] = "2525",
            ["MAIL_HOST"] = "smtp.gmail.com",
            ["MAIL_PORT"] = "587"
        });

        var settings = MailConfiguration.Resolve(configuration);

        Assert.Equal("smtp.gmail.com", settings.Host);
        Assert.Equal(587, settings.Port);
    }

    [Fact]
    public void Resolve_FallsBackOnTheLegacySmtpSubSection()
    {
        var configuration = Build(new Dictionary<string, string?>
        {
            ["Email:Smtp:Host"] = "legacy.example.org",
            ["Email:Smtp:Port"] = "465",
            ["Email:Smtp:Username"] = "legacy-user",
            ["Email:Smtp:Password"] = "legacy-password"
        });

        var settings = MailConfiguration.Resolve(configuration);

        Assert.Equal("legacy.example.org", settings.Host);
        Assert.Equal(465, settings.Port);
        Assert.Equal("legacy-user", settings.Username);
        Assert.Equal("legacy-password", settings.Password);
    }

    [Fact]
    public void Resolve_ReadsTheCanonicalEmailSection()
    {
        var configuration = Build(new Dictionary<string, string?>
        {
            ["Email:Host"] = "relay.example.org",
            ["Email:Port"] = "465",
            ["Email:Username"] = "user",
            ["Email:Password"] = "password",
            ["Email:FromAddress"] = "noreply@example.org",
            ["Email:FromName"] = "Example",
            ["Email:PublicWebUrl"] = "https://app.example.org",
            ["Email:OutboxDirectory"] = "var/outbox"
        });

        var settings = MailConfiguration.Resolve(configuration);

        Assert.Equal("relay.example.org", settings.Host);
        Assert.Equal(465, settings.Port);
        Assert.Equal("noreply@example.org", settings.FromAddress);
        Assert.Equal("Example", settings.FromName);
        Assert.Equal("https://app.example.org", settings.PublicWebUrl);
        Assert.Equal("var/outbox", settings.OutboxDirectory);
    }

    // ------------------------------------------------------- placeholders

    [Fact]
    public void Resolve_ExpandsThePlaceholdersOfTheFromName()
    {
        var configuration = Build(new Dictionary<string, string?>
        {
            ["APP_NAME"] = "Gestion des employés",
            ["MAIL_FROM_NAME"] = "${APP_NAME}",
            ["MAIL_FROM_ADDRESS"] = "usermyb@gmail.com"
        });

        var settings = MailConfiguration.Resolve(configuration);

        Assert.Equal("Gestion des employés", settings.FromName);
        Assert.Equal("usermyb@gmail.com", settings.FromAddress);
    }

    [Fact]
    public void Resolve_KeepsAnUnknownPlaceholderUntouched()
    {
        var configuration = Build(new Dictionary<string, string?>
        {
            ["MAIL_FROM_NAME"] = "${UNKNOWN_VARIABLE}"
        });

        var settings = MailConfiguration.Resolve(configuration);

        Assert.Equal("${UNKNOWN_VARIABLE}", settings.FromName);
    }

    // ------------------------------------------------------------- scheme

    [Theory]
    [InlineData("null", null)]
    [InlineData("NULL", null)]
    [InlineData("none", null)]
    [InlineData("starttls", "starttls")]
    [InlineData("smtps", "smtps")]
    [InlineData("ssl", "ssl")]
    public void Resolve_NormalizesTheScheme(string raw, string? expected)
    {
        var configuration = Build(new Dictionary<string, string?>
        {
            ["MAIL_SCHEME"] = raw
        });

        var settings = MailConfiguration.Resolve(configuration);

        Assert.Equal(expected, settings.Scheme);
    }

    // ---------------------------------------------------------------- TLS

    [Fact]
    public void Settings_RequiresStartTlsOnTheStandardSubmissionPort()
    {
        var configuration = Build(new Dictionary<string, string?>
        {
            ["MAIL_HOST"] = "smtp.gmail.com",
            ["MAIL_PORT"] = "587",
            ["MAIL_SCHEME"] = "null"
        });

        var settings = MailConfiguration.Resolve(configuration);

        Assert.False(settings.UsesImplicitTls);
        Assert.True(settings.RequiresStartTls);
    }

    [Fact]
    public void Settings_UsesImplicitTlsOnTheSubmissionPort()
    {
        var configuration = Build(new Dictionary<string, string?>
        {
            ["MAIL_HOST"] = "smtp.gmail.com",
            ["MAIL_PORT"] = "465"
        });

        var settings = MailConfiguration.Resolve(configuration);

        Assert.True(settings.UsesImplicitTls);
        Assert.False(settings.RequiresStartTls);
    }

    [Fact]
    public void Settings_UsesImplicitTlsWhenTheSchemeIsSmtps()
    {
        var configuration = Build(new Dictionary<string, string?>
        {
            ["MAIL_HOST"] = "smtp.gmail.com",
            ["MAIL_PORT"] = "587",
            ["MAIL_SCHEME"] = "smtps"
        });

        var settings = MailConfiguration.Resolve(configuration);

        Assert.True(settings.UsesImplicitTls);
        Assert.False(settings.RequiresStartTls);
    }

    // ------------------------------------------------------------- fallback

    [Fact]
    public void Settings_IsNotConfiguredWithoutHost()
    {
        var configuration = Build(new Dictionary<string, string?>
        {
            ["MAIL_MAILER"] = "smtp"
        });

        var settings = MailConfiguration.Resolve(configuration);

        Assert.False(settings.IsSmtpConfigured);
    }

    [Fact]
    public void Settings_IsNotConfiguredWhenTheMailerIsNotSmtp()
    {
        var configuration = Build(new Dictionary<string, string?>
        {
            ["MAIL_MAILER"] = "log",
            ["MAIL_HOST"] = "smtp.gmail.com"
        });

        var settings = MailConfiguration.Resolve(configuration);

        Assert.False(settings.IsSmtpConfigured);
    }

    [Fact]
    public async Task Sender_WritesToTheOutbox_WhenNoRelayIsConfigured()
    {
        var outbox = Path.Combine(Path.GetTempPath(), $"emp_mail_outbox_{Guid.NewGuid():N}");
        var configuration = Build(new Dictionary<string, string?>
        {
            ["Email:OutboxDirectory"] = outbox
        });

        var settings = MailConfiguration.Resolve(configuration);
        var sender = new EmailSender(
            settings,
            new StubHostEnvironment(),
            NullLogger<EmailSender>.Instance);

        var result = await sender.SendAsync(
            new EmailMessage("user@example.org", "Verification", "The token is 1234."));

        try
        {
            Assert.True(result.Success);
            Assert.NotNull(result.OutboxPath);
            Assert.True(File.Exists(result.OutboxPath));

            var content = await File.ReadAllTextAsync(result.OutboxPath!);
            Assert.Contains("To: user@example.org", content);
            Assert.Contains("The token is 1234.", content);
        }
        finally
        {
            if (Directory.Exists(outbox))
            {
                Directory.Delete(outbox, recursive: true);
            }
        }
    }

    [Fact]
    public void Resolve_IgnoresAnInvalidPort()
    {
        var configuration = Build(new Dictionary<string, string?>
        {
            ["MAIL_PORT"] = "not-a-port"
        });

        var settings = MailConfiguration.Resolve(configuration);

        Assert.Equal(587, settings.Port);
    }

    [Fact]
    public void Resolve_ReadsTheTimeout()
    {
        var configuration = Build(new Dictionary<string, string?>
        {
            ["MAIL_TIMEOUT_SECONDS"] = "12"
        });

        var settings = MailConfiguration.Resolve(configuration);

        Assert.Equal(12, settings.TimeoutSeconds);
    }

    [Fact]
    public void Resolve_AcceptsTheRevocationCheckFailureByDefault()
    {
        var settings = MailConfiguration.Resolve(Build(new Dictionary<string, string?>()));

        Assert.True(settings.AllowRevocationCheckFailure);
    }

    [Theory]
    [InlineData("false", false)]
    [InlineData("0", false)]
    [InlineData("non", false)]
    [InlineData("true", true)]
    [InlineData("1", true)]
    [InlineData("oui", true)]
    public void Resolve_ReadsTheRevocationCheckFailureFlag(string raw, bool expected)
    {
        var configuration = Build(new Dictionary<string, string?>
        {
            ["MAIL_ALLOW_REVOCATION_CHECK_FAILURE"] = raw
        });

        var settings = MailConfiguration.Resolve(configuration);

        Assert.Equal(expected, settings.AllowRevocationCheckFailure);
    }

    // ----------------------------------------------------------- utilities

    private static IConfiguration Build(Dictionary<string, string?> values)
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(values)
            .Build();
    }

    private sealed class StubHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";
        public string ApplicationName { get; set; } = "EmployeeManagement.Tests";
        public string ContentRootPath { get; set; } = Path.GetTempPath();
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; }
            = new Microsoft.Extensions.FileProviders.NullFileProvider();
    }
}
