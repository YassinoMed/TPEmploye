using EmployeeManagement.Models;

namespace EmployeeManagement.Web.Services;

public interface IReportsService
{
    Task<DashboardStats> GetDashboardStatsAsync(DateTime? from = null, DateTime? to = null);
    Task<List<DepartmentSummary>> GetDepartmentSummaryAsync(DateTime? from = null, DateTime? to = null);
    Task<List<GenderSummary>> GetGenderSummaryAsync(DateTime? from = null, DateTime? to = null);

    /// <summary>
    /// Exports the reports using the requested format (csv, xlsx or pdf).
    /// </summary>
    Task<byte[]> ExportReportsAsync(DateTime? from = null, DateTime? to = null, string format = "csv");
}
