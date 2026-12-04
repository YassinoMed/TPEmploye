using ClosedXML.Excel;
using EmployeeManagement.Models;

namespace EmployeeManagement.Api.Services;

/// <summary>
/// Builds Excel (.xlsx) workbooks for the employee, department and report exports.
/// </summary>
/// <remarks>
/// Strings are written as shared strings (never as formulas), so a value such as
/// <c>=CMD()</c> stays inert text in Excel and LibreOffice.
/// </remarks>
public static class ExcelExport
{
    private static readonly string[] EmployeeHeaders =
    {
        "EmployeeId", "FirstName", "LastName", "Email", "DateOfBirth", "Gender",
        "DepartmentId", "DepartmentName", "PhotoPath"
    };

    private static readonly string[] DepartmentHeaders =
    {
        "DepartmentId", "DepartmentName", "EmployeeCount", "CreatedAt"
    };

    public static byte[] BuildEmployeesWorkbook(IReadOnlyList<Employee> employees)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Employees");

        WriteHeader(sheet, EmployeeHeaders);

        var row = 2;
        foreach (var employee in employees)
        {
            sheet.Cell(row, 1).Value = employee.EmployeeId;
            sheet.Cell(row, 2).Value = employee.FirstName;
            sheet.Cell(row, 3).Value = employee.LastName;
            sheet.Cell(row, 4).Value = employee.Email;
            sheet.Cell(row, 5).Value = employee.DateOfBirth;
            sheet.Cell(row, 5).Style.DateFormat.Format = "yyyy-mm-dd";
            sheet.Cell(row, 6).Value = employee.Gender.ToString();
            sheet.Cell(row, 7).Value = employee.DepartmentId;
            sheet.Cell(row, 8).Value = employee.Department?.DepartmentName ?? string.Empty;
            sheet.Cell(row, 9).Value = employee.PhotoPath ?? string.Empty;
            row++;
        }

        ApplyAutoFilterAndWidths(sheet, EmployeeHeaders.Length, row - 1);
        return Save(workbook);
    }

    public static byte[] BuildDepartmentsWorkbook(IReadOnlyList<Department> departments)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Departments");

        WriteHeader(sheet, DepartmentHeaders);

        var row = 2;
        foreach (var department in departments)
        {
            sheet.Cell(row, 1).Value = department.DepartmentId;
            sheet.Cell(row, 2).Value = department.DepartmentName;
            sheet.Cell(row, 3).Value = department.EmployeeCount;
            sheet.Cell(row, 4).Value = department.CreatedAt;
            sheet.Cell(row, 4).Style.DateFormat.Format = "yyyy-mm-dd hh:mm:ss";
            row++;
        }

        ApplyAutoFilterAndWidths(sheet, DepartmentHeaders.Length, row - 1);
        return Save(workbook);
    }

    public static byte[] BuildReportsWorkbook(
        DashboardStats stats,
        IReadOnlyList<DepartmentSummary> departments,
        IReadOnlyList<GenderSummary> genders)
    {
        using var workbook = new XLWorkbook();

        var summarySheet = workbook.AddWorksheet("Summary");
        WriteHeader(summarySheet, new[] { "Metric", "Value" });
        summarySheet.Cell(2, 1).Value = "TotalEmployees";
        summarySheet.Cell(2, 2).Value = stats.TotalEmployees;
        summarySheet.Cell(3, 1).Value = "TotalDepartments";
        summarySheet.Cell(3, 2).Value = stats.TotalDepartments;
        ApplyAutoFilterAndWidths(summarySheet, 2, 3);

        var departmentSheet = workbook.AddWorksheet("ByDepartment");
        WriteHeader(departmentSheet, new[] { "DepartmentId", "DepartmentName", "EmployeeCount" });
        var row = 2;
        foreach (var department in departments)
        {
            departmentSheet.Cell(row, 1).Value = department.DepartmentId;
            departmentSheet.Cell(row, 2).Value = department.DepartmentName;
            departmentSheet.Cell(row, 3).Value = department.EmployeeCount;
            row++;
        }
        ApplyAutoFilterAndWidths(departmentSheet, 3, row - 1);

        var genderSheet = workbook.AddWorksheet("ByGender");
        WriteHeader(genderSheet, new[] { "Gender", "Count" });
        row = 2;
        foreach (var gender in genders)
        {
            genderSheet.Cell(row, 1).Value = gender.Gender.ToString();
            genderSheet.Cell(row, 2).Value = gender.Count;
            row++;
        }
        ApplyAutoFilterAndWidths(genderSheet, 2, row - 1);

        return Save(workbook);
    }

    private static void WriteHeader(IXLWorksheet sheet, IReadOnlyList<string> headers)
    {
        for (var index = 0; index < headers.Count; index++)
        {
            var cell = sheet.Cell(1, index + 1);
            cell.Value = headers[index];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#1F4E79");
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        }
    }

    private static void ApplyAutoFilterAndWidths(IXLWorksheet sheet, int columnCount, int lastRow)
    {
        if (lastRow >= 1)
        {
            sheet.Range(1, 1, lastRow, columnCount).SetAutoFilter();
        }

        sheet.SheetView.FreezeRows(1);

        for (var column = 1; column <= columnCount; column++)
        {
            sheet.Column(column).Width = 18;
        }

        sheet.Column(2).Width = 24;
    }

    private static byte[] Save(XLWorkbook workbook)
    {
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }
}
