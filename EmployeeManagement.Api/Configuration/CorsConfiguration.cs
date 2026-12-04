namespace EmployeeManagement.Api.Configuration;

/// <summary>
/// Resolves the browser origins that are allowed to call the API.
/// <para>
/// Origins are read from the <c>Cors:AllowedOrigins</c> configuration key
/// (comma separated). The legacy root key <c>AllowedCorsOrigins</c> is still
/// honoured so existing deployments keep working. When nothing is configured
/// the development origin of the Blazor client is used: the policy never
/// degrades to <c>AllowAnyOrigin</c>.
/// </para>
/// </summary>
public static class CorsConfiguration
{
    public const string PolicyName = "AllowBlazorClient";
    public const string SectionName = "Cors";
    public const string AllowedOriginsKey = "AllowedOrigins";
    public const string LegacyAllowedOriginsKey = "AllowedCorsOrigins";
    public const string DefaultDevelopmentOrigin = "http://localhost:5281";

    public static IReadOnlyList<string> ResolveAllowedOrigins(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var configured = configuration[$"{SectionName}:{AllowedOriginsKey}"];
        if (string.IsNullOrWhiteSpace(configured))
        {
            configured = configuration[LegacyAllowedOriginsKey];
        }

        var origins = (configured ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(origin => !string.IsNullOrWhiteSpace(origin))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return origins.Length > 0 ? origins : new[] { DefaultDevelopmentOrigin };
    }
}
