using System.Text;
using System.Text.RegularExpressions;

namespace EmployeeManagement.Api.Configuration;

/// <summary>
/// Loads the local <c>.env</c> file used to keep the SMTP credentials out of
/// the versioned configuration.
/// </summary>
/// <remarks>
/// <para>
/// Docker Compose reads <c>.env</c> on its own, but a plain
/// <c>dotnet run</c> does not: without this loader, the <c>MAIL_*</c>
/// variables of the file were silently ignored and the API kept using the
/// development Mailpit relay (or the file outbox). The file is therefore
/// loaded as a configuration source placed <strong>before</strong> the
/// environment-variable provider, so the precedence is:
/// </para>
/// <list type="number">
///   <item>command-line arguments;</item>
///   <item>real environment variables;</item>
///   <item><c>.env</c> file;</item>
///   <item><c>appsettings.json</c> / <c>appsettings.{Environment}.json</c>.</item>
/// </list>
/// <para>
/// The file is only loaded outside the <c>Testing</c> environment: the test
/// suite relies on the deterministic file outbox and must never contact a real
/// relay.
/// </para>
/// </remarks>
public static class DotEnvConfiguration
{
    private static readonly Regex KeyPattern = new(
        @"^[A-Za-z_][A-Za-z0-9_]*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// Finds and parses the closest <c>.env</c> file.
    /// </summary>
    /// <param name="startDirectories">
    /// Directories from which the search starts. For each one, the directory
    /// and its parents are inspected until the solution file is reached.
    /// </param>
    /// <returns>The parsed values, or an empty dictionary when no file exists.</returns>
    public static IReadOnlyDictionary<string, string?> Load(params string[] startDirectories)
    {
        var path = Find(startDirectories);
        return path is null
            ? new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
            : Parse(File.ReadLines(path));
    }

    /// <summary>
    /// Keeps the <c>.env</c> values that are not already provided by a real
    /// environment variable or a command-line argument.
    /// </summary>
    /// <remarks>
    /// The configuration providers of the host are registered before the
    /// <c>.env</c> source, so adding every value would make the file override
    /// the deployment environment. This filter preserves the usual precedence:
    /// command line, then real environment variables, then <c>.env</c>, then
    /// <c>appsettings</c>.
    /// </remarks>
    /// <param name="values">The values parsed from the file.</param>
    /// <param name="environmentVariable">Reads a real environment variable.</param>
    /// <param name="arguments">The command-line arguments of the host.</param>
    public static IReadOnlyDictionary<string, string?> SelectOverrides(
        IReadOnlyDictionary<string, string?> values,
        Func<string, string?> environmentVariable,
        IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(environmentVariable);
        ArgumentNullException.ThrowIfNull(arguments);

        var overrides = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

        foreach (var (key, value) in values)
        {
            if (environmentVariable(key) is not null
                || IsCommandLineOverride(arguments, key))
            {
                continue;
            }

            overrides[key] = value;
        }

        return overrides;
    }

    /// <summary>
    /// Finds the closest <c>.env</c> file without reading it.
    /// </summary>
    public static string? Find(params string[] startDirectories)
    {
        var visited = new HashSet<string>(StringComparer.Ordinal);

        foreach (var start in startDirectories)
        {
            if (string.IsNullOrWhiteSpace(start) || !Directory.Exists(start))
            {
                continue;
            }

            var directory = new DirectoryInfo(Path.GetFullPath(start));
            while (directory is not null && visited.Add(directory.FullName))
            {
                var candidate = Path.Combine(directory.FullName, ".env");
                if (File.Exists(candidate))
                {
                    return candidate;
                }

                // Do not walk above the project: a .env belonging to another
                // sample of the repository must never leak into this API.
                if (File.Exists(Path.Combine(directory.FullName, "EmployeeManagement.sln")))
                {
                    break;
                }

                directory = directory.Parent;
            }
        }

        return null;
    }

    /// <summary>
    /// Parses the content of a <c>.env</c> file.
    /// </summary>
    /// <remarks>
    /// Supported syntax: blank lines, <c>#</c> comments, an optional
    /// <c>export</c> prefix, single- or double-quoted values and inline
    /// comments after an unquoted value. Keys must match
    /// <c>[A-Za-z_][A-Za-z0-9_]*</c>; invalid lines are ignored.
    /// </remarks>
    public static IReadOnlyDictionary<string, string?> Parse(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

        foreach (var rawLine in lines)
        {
            // A BOM is common in .env files saved by Windows editors; it must
            // not turn the first key into an invalid identifier.
            var line = rawLine.Trim().TrimStart('\uFEFF');
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            if (line.StartsWith("export ", StringComparison.Ordinal))
            {
                line = line["export ".Length..].TrimStart();
            }

            var separator = line.IndexOf('=');
            if (separator <= 0)
            {
                continue;
            }

            var key = line[..separator].Trim();
            if (!KeyPattern.IsMatch(key))
            {
                continue;
            }

            values[key] = NormalizeValue(line[(separator + 1)..].Trim());
        }

        return values;
    }

    private static string NormalizeValue(string value)
    {
        if (value.Length >= 2 && value[0] == '"' && value[^1] == '"')
        {
            return UnescapeDoubleQuoted(value[1..^1]);
        }

        if (value.Length >= 2 && value[0] == '\'' && value[^1] == '\'')
        {
            return value[1..^1];
        }

        // An unquoted value may be followed by an inline comment: keep the
        // part before the first whitespace-prefixed '#'.
        var comment = value.IndexOf(" #", StringComparison.Ordinal);
        return comment >= 0 ? value[..comment].TrimEnd() : value;
    }

    private static string UnescapeDoubleQuoted(string value)
    {
        if (!value.Contains('\\', StringComparison.Ordinal))
        {
            return value;
        }

        var builder = new StringBuilder(value.Length);
        for (var index = 0; index < value.Length; index++)
        {
            var current = value[index];
            if (current != '\\' || index + 1 >= value.Length)
            {
                builder.Append(current);
                continue;
            }

            var escaped = value[++index];
            builder.Append(escaped switch
            {
                'n' => '\n',
                'r' => '\r',
                't' => '\t',
                '"' => '"',
                '\\' => '\\',
                _ => escaped,
            });
        }

        return builder.ToString();
    }

    /// <summary>
    /// <c>true</c> when the command line overrides the given key, either
    /// directly, through its .NET configuration path
    /// (<c>ConnectionStrings__DefaultConnection</c> ↔
    /// <c>--ConnectionStrings:DefaultConnection</c>) or, for a flat
    /// <c>MAIL_*</c> alias, through the canonical <c>--Email:*</c> key.
    /// </summary>
    private static bool IsCommandLineOverride(IReadOnlyList<string> arguments, string key)
    {
        var isMailAlias = key.StartsWith("MAIL_", StringComparison.OrdinalIgnoreCase);
        var alias = isMailAlias ? key["MAIL_".Length..] : key;
        var normalizedKey = Normalize(key);
        var normalizedAlias = Normalize(alias);

        foreach (var argument in arguments)
        {
            if (!argument.StartsWith("--", StringComparison.Ordinal))
            {
                continue;
            }

            var option = argument[2..];
            var separator = option.IndexOf('=');
            var name = separator >= 0 ? option[..separator] : option;

            if (name.Equals(key, StringComparison.OrdinalIgnoreCase)
                || Normalize(name).Equals(normalizedKey, StringComparison.Ordinal))
            {
                return true;
            }

            // `--Email:Host` and the legacy `--Email:Smtp:Host` both override
            // the flat MAIL_HOST alias. The leaf comparison keeps unrelated
            // keys such as `--Email:PublicWebUrl` from suppressing every
            // MAIL_* value of the file.
            if (!isMailAlias || !name.StartsWith("Email:", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var leaf = name[(name.LastIndexOf(':') + 1)..];
            if (Normalize(leaf).Equals(normalizedAlias, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static string Normalize(string value)
    {
        return value
            .Replace("_", string.Empty, StringComparison.Ordinal)
            .Replace(":", string.Empty, StringComparison.Ordinal)
            .ToLowerInvariant();
    }
}
