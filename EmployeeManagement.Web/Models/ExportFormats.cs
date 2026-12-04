namespace EmployeeManagement.Web.Models;

/// <summary>
/// Export formats offered by the user interface.
/// </summary>
public static class ExportFormats
{
    public const string Csv = "csv";
    public const string Xlsx = "xlsx";
    public const string Pdf = "pdf";

    /// <summary>
    /// File extension (without the dot) matching the format.
    /// </summary>
    public static string GetExtension(string format) => format switch
    {
        Xlsx => "xlsx",
        Pdf => "pdf",
        _ => "csv"
    };

    /// <summary>
    /// MIME type matching the format.
    /// </summary>
    public static string GetContentType(string format) => format switch
    {
        Xlsx => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        Pdf => "application/pdf",
        _ => "text/csv"
    };
}
