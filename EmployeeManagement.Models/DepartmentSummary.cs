namespace EmployeeManagement.Models;

/// <summary>
/// Summary of employee count per department.
/// </summary>
public class DepartmentSummary
{
    public int DepartmentId { get; set; }
    public string DepartmentName { get; set; } = string.Empty;
    public int EmployeeCount { get; set; }
}

/// <summary>
/// Summary of employee count by gender.
/// </summary>
public class GenderSummary
{
    public Gender Gender { get; set; }
    public int Count { get; set; }
}

/// <summary>
/// Overall dashboard statistics.
/// </summary>
public class DashboardStats
{
    public int TotalEmployees { get; set; }
    public int TotalDepartments { get; set; }
    public List<DepartmentSummary> DepartmentBreakdown { get; set; } = new();
    public List<GenderSummary> GenderBreakdown { get; set; } = new();
}
