namespace EmployeeManagement.Api.Configuration;

/// <summary>
/// Credentials used when the database is bootstrapped.
/// <para>
/// The administrator account is created once, on an empty database. Its
/// password must be provided through the environment in production
/// (<c>Seed__AdminPassword</c>); the value stored in <c>appsettings.json</c> is
/// a development default only.
/// </para>
/// <para>
/// The optional demonstration account is disabled by default. When
/// <c>DemoCredentials:Enabled</c> is true, the API creates the matching
/// account and the login page displays its credentials. Nothing is displayed
/// and no account is created while the feature stays off.
/// </para>
/// </summary>
public sealed class SeedSettings
{
    public const string SectionName = "Seed";
    public const string DemoSectionName = "DemoCredentials";

    public string AdminUsername { get; init; } = "admin";

    public string? AdminPassword { get; init; }

    public bool DemoEnabled { get; init; }

    public string? DemoUsername { get; init; }

    public string? DemoPassword { get; init; }

    /// <summary>True when the demonstration account can actually be created.</summary>
    public bool HasUsableDemoCredentials =>
        DemoEnabled
        && !string.IsNullOrWhiteSpace(DemoUsername)
        && !string.IsNullOrWhiteSpace(DemoPassword);

    public static SeedSettings FromConfiguration(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var seed = configuration.GetSection(SectionName);
        var demo = configuration.GetSection(DemoSectionName);

        return new SeedSettings
        {
            AdminUsername = Fallback(seed["AdminUsername"], "admin"),
            AdminPassword = seed["AdminPassword"],
            DemoEnabled = ParseBoolean(demo["Enabled"]),
            DemoUsername = demo["Username"],
            DemoPassword = demo["Password"]
        };
    }

    private static string Fallback(string? value, string fallback) =>
        string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();

    private static bool ParseBoolean(string? value) =>
        bool.TryParse(value, out var parsed) && parsed;
}
