using System.Text;

namespace EmployeeManagement.Api.Services;

/// <summary>
/// Small helper for building CSV exports safely.
/// </summary>
public static class CsvExport
{
    /// <summary>
    /// Escapes double quotes and neutralises spreadsheet formula prefixes
    /// (<c>=</c>, <c>+</c>, <c>-</c>, <c>@</c>) so exported values are not
    /// interpreted as formulas by Excel or LibreOffice.
    /// </summary>
    public static string Escape(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var safe = value;
        if (safe[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            safe = "'" + safe;
        }

        return safe.Replace("\"", "\"\"");
    }

    public static byte[] ToUtf8Bytes(StringBuilder builder)
    {
        return Encoding.UTF8.GetBytes(builder.ToString());
    }
}
