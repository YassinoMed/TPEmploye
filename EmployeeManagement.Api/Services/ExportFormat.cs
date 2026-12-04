namespace EmployeeManagement.Api.Services;

/// <summary>
/// Output formats supported by the export endpoints.
/// </summary>
public enum ExportFormat
{
    /// <summary>Comma-separated values (text/csv).</summary>
    Csv,

    /// <summary>Office Open XML workbook (.xlsx).</summary>
    Xlsx,

    /// <summary>Portable Document Format (application/pdf).</summary>
    Pdf
}

/// <summary>
/// Parsing and metadata helpers for the export formats.
/// </summary>
public static class ExportFormats
{
    /// <summary>
    /// Parses the requested format. An empty value keeps the historical CSV default.
    /// </summary>
    public static bool TryParse(string? value, out ExportFormat format)
    {
        format = ExportFormat.Csv;

        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        switch (value.Trim().ToLowerInvariant())
        {
            case "csv":
                format = ExportFormat.Csv;
                return true;
            case "xlsx":
            case "excel":
                format = ExportFormat.Xlsx;
                return true;
            case "pdf":
                format = ExportFormat.Pdf;
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// File extension (without the dot) matching the format.
    /// </summary>
    public static string GetExtension(ExportFormat format) => format switch
    {
        ExportFormat.Xlsx => "xlsx",
        ExportFormat.Pdf => "pdf",
        _ => "csv"
    };

    /// <summary>
    /// MIME type matching the format.
    /// </summary>
    public static string GetContentType(ExportFormat format) => format switch
    {
        ExportFormat.Xlsx => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        ExportFormat.Pdf => "application/pdf",
        _ => "text/csv"
    };
}
