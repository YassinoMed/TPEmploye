using EmployeeManagement.Api.Configuration;

namespace EmployeeManagement.Tests;

/// <summary>
/// Covers the local <c>.env</c> loader used by <c>dotnet run</c>: Docker
/// Compose reads the file on its own, but the API must also honour it when it
/// is started directly from the CLI.
/// </summary>
public class DotEnvConfigurationTests
{
    [Fact]
    public void Parse_ReadsKeysValuesCommentsAndExportPrefix()
    {
        var values = DotEnvConfiguration.Parse(new[]
        {
            "# SMTP configuration",
            string.Empty,
            "MAIL_MAILER=smtp",
            "export MAIL_HOST=smtp.gmail.com",
            "MAIL_PORT=587 # submission port",
            "MAIL_FROM_ADDRESS=\"usermyb@gmail.com\"",
            "MAIL_FROM_NAME='${APP_NAME}'",
            "INVALID LINE",
            "1INVALID=value"
        });

        Assert.Equal("smtp", values["MAIL_MAILER"]);
        Assert.Equal("smtp.gmail.com", values["MAIL_HOST"]);
        Assert.Equal("587", values["MAIL_PORT"]);
        Assert.Equal("usermyb@gmail.com", values["MAIL_FROM_ADDRESS"]);
        Assert.Equal("${APP_NAME}", values["MAIL_FROM_NAME"]);
        Assert.False(values.ContainsKey("INVALID LINE"));
        Assert.False(values.ContainsKey("1INVALID"));
    }

    [Fact]
    public void Parse_UnescapesDoubleQuotedValues()
    {
        var values = DotEnvConfiguration.Parse(new[]
        {
            "MULTILINE=\"first\\nsecond\"",
            "QUOTED=\"a \\\"quoted\\\" value\""
        });

        Assert.Equal("first\nsecond", values["MULTILINE"]);
        Assert.Equal("a \"quoted\" value", values["QUOTED"]);
    }

    [Fact]
    public void Parse_KeepsAHashThatIsNotAnInlineComment()
    {
        var values = DotEnvConfiguration.Parse(new[]
        {
            "MAIL_PASSWORD=app#password",
            "MAIL_USERNAME=user # comment"
        });

        Assert.Equal("app#password", values["MAIL_PASSWORD"]);
        Assert.Equal("user", values["MAIL_USERNAME"]);
    }

    [Fact]
    public void Find_StopsAtTheSolutionFile()
    {
        var root = Path.Combine(Path.GetTempPath(), $"emp_dotenv_{Guid.NewGuid():N}");
        var project = Path.Combine(root, "TP10", "EmployeeManagement");
        var api = Path.Combine(project, "EmployeeManagement.Api");
        Directory.CreateDirectory(api);
        File.WriteAllText(Path.Combine(project, "EmployeeManagement.sln"), string.Empty);
        File.WriteAllText(Path.Combine(project, ".env"), "MAIL_HOST=relay.example.org");

        try
        {
            var path = DotEnvConfiguration.Find(api);

            Assert.Equal(Path.Combine(project, ".env"), path);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Load_ReturnsAnEmptyDictionaryWhenNoFileExists()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"emp_dotenv_empty_{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "EmployeeManagement.sln"), string.Empty);

        try
        {
            var values = DotEnvConfiguration.Load(directory);

            Assert.Empty(values);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void SelectOverrides_KeepsTheValuesThatAreNotOverridden()
    {
        var values = new Dictionary<string, string?>
        {
            ["MAIL_HOST"] = "smtp.gmail.com",
            ["MAIL_PORT"] = "587",
        };

        var overrides = DotEnvConfiguration.SelectOverrides(
            values,
            _ => null,
            Array.Empty<string>());

        Assert.Equal("smtp.gmail.com", overrides["MAIL_HOST"]);
        Assert.Equal("587", overrides["MAIL_PORT"]);
    }

    [Fact]
    public void SelectOverrides_RealEnvironmentWinsEvenWhenItIsEmpty()
    {
        var values = new Dictionary<string, string?>
        {
            ["MAIL_HOST"] = "smtp.gmail.com",
            ["MAIL_PORT"] = "587",
        };

        var environment = new Dictionary<string, string?>
        {
            ["MAIL_HOST"] = string.Empty,
        };

        var overrides = DotEnvConfiguration.SelectOverrides(
            values,
            key => environment.GetValueOrDefault(key),
            Array.Empty<string>());

        Assert.False(overrides.ContainsKey("MAIL_HOST"));
        Assert.Equal("587", overrides["MAIL_PORT"]);
    }

    [Fact]
    public void SelectOverrides_CanonicalCommandLineKeyOnlySkipsItsOwnAlias()
    {
        var values = new Dictionary<string, string?>
        {
            ["MAIL_MAILER"] = "smtp",
            ["MAIL_HOST"] = "smtp.gmail.com",
            ["MAIL_PORT"] = "587",
        };

        var overrides = DotEnvConfiguration.SelectOverrides(
            values,
            _ => null,
            new[] { "--Email:Host=relay.example.org" });

        Assert.False(overrides.ContainsKey("MAIL_HOST"));
        Assert.Equal("587", overrides["MAIL_PORT"]);
        Assert.Equal("smtp", overrides["MAIL_MAILER"]);
    }

    [Fact]
    public void SelectOverrides_LegacyAndDoubleUnderscoreCommandLineKeysAreRecognized()
    {
        var values = new Dictionary<string, string?>
        {
            ["MAIL_HOST"] = "smtp.gmail.com",
            ["MAIL_PORT"] = "587",
            ["ConnectionStrings__DefaultConnection"] = "Data Source=file.db",
        };

        var overrides = DotEnvConfiguration.SelectOverrides(
            values,
            _ => null,
            new[]
            {
                "--Email:Smtp:Port=2525",
                "--ConnectionStrings:DefaultConnection=Data Source=test.db",
            });

        Assert.False(overrides.ContainsKey("MAIL_PORT"));
        Assert.False(overrides.ContainsKey("ConnectionStrings__DefaultConnection"));
        Assert.Equal("smtp.gmail.com", overrides["MAIL_HOST"]);
    }

    [Fact]
    public void SelectOverrides_UnrelatedCommandLineArgumentsDoNotSuppressTheFile()
    {
        var values = new Dictionary<string, string?>
        {
            ["MAIL_HOST"] = "smtp.gmail.com",
        };

        var overrides = DotEnvConfiguration.SelectOverrides(
            values,
            _ => null,
            new[] { "--urls", "http://127.0.0.1:5390", "--Email:PublicWebUrl=http://localhost:5281" });

        Assert.Equal("smtp.gmail.com", overrides["MAIL_HOST"]);
    }

    [Fact]
    public void Parse_IgnoresAByteOrderMark()
    {
        var values = DotEnvConfiguration.Parse(new[] { "\uFEFFMAIL_HOST=smtp.gmail.com" });

        Assert.Equal("smtp.gmail.com", values["MAIL_HOST"]);
    }
}
