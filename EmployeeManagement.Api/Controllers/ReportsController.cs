using EmployeeManagement.Api.Data;
using EmployeeManagement.Api.Repositories;
using EmployeeManagement.Api.Services;
using EmployeeManagement.Models;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Text;

namespace EmployeeManagement.Api.Controllers;

[Route("api/v{version:apiVersion}/reports")]
[Route("api/reports")]
[ApiVersion("1.0")]
[ApiController]
[Authorize(Policy = "UserOrAdmin")]
public class ReportsController : ControllerBase
{
    private readonly IDepartmentRepository _departmentRepository;
    private readonly AppDbContext _dbContext;
    private readonly ILogger<ReportsController> _logger;

    public ReportsController(
        IDepartmentRepository departmentRepository,
        AppDbContext dbContext,
        ILogger<ReportsController> logger)
    {
        _departmentRepository = departmentRepository;
        _dbContext = dbContext;
        _logger = logger;
    }

    private async Task<List<Employee>> GetFilteredEmployeesAsync(DateTime? from, DateTime? to)
    {
        var query = _dbContext.Employees
            .AsNoTracking()
            .Include(e => e.Department)
            .Where(e => !e.IsDeleted)
            .AsQueryable();

        if (from.HasValue)
        {
            var start = from.Value.Date;
            query = query.Where(e => e.CreatedAt >= start);
        }

        if (to.HasValue)
        {
            var endExclusive = to.Value.Date.AddDays(1);
            query = query.Where(e => e.CreatedAt < endExclusive);
        }

        return await query.ToListAsync();
    }

    private bool IsInvalidRange(DateTime? from, DateTime? to)
    {
        return from.HasValue && to.HasValue && from.Value.Date > to.Value.Date;
    }

    [HttpGet("dashboard")]
    public async Task<ActionResult<DashboardStats>> GetDashboardStats(
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to)
    {
        try
        {
            if (IsInvalidRange(from, to))
            {
                return BadRequest("The start date must be before or equal to the end date.");
            }

            var employees = await GetFilteredEmployeesAsync(from, to);
            var departments = (await _departmentRepository.GetDepartments()).ToList();

            var stats = BuildDashboardStats(employees, departments);

            return Ok(stats);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving dashboard stats.");
            return StatusCode(StatusCodes.Status500InternalServerError,
                "Error retrieving dashboard statistics.");
        }
    }

    [HttpGet("departments")]
    public async Task<ActionResult<IEnumerable<DepartmentSummary>>> GetDepartmentSummary(
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to)
    {
        try
        {
            if (IsInvalidRange(from, to))
            {
                return BadRequest("The start date must be before or equal to the end date.");
            }

            var employees = await GetFilteredEmployeesAsync(from, to);
            var departments = (await _departmentRepository.GetDepartments()).ToList();

            var summary = BuildDepartmentSummary(employees, departments);

            return Ok(summary);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving department summary.");
            return StatusCode(StatusCodes.Status500InternalServerError,
                "Error retrieving department summary.");
        }
    }

    [HttpGet("genders")]
    public async Task<ActionResult<IEnumerable<GenderSummary>>> GetGenderSummary(
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to)
    {
        try
        {
            if (IsInvalidRange(from, to))
            {
                return BadRequest("The start date must be before or equal to the end date.");
            }

            var employees = await GetFilteredEmployeesAsync(from, to);

            var summary = BuildGenderSummary(employees);

            return Ok(summary);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving gender summary.");
            return StatusCode(StatusCodes.Status500InternalServerError,
                "Error retrieving gender summary.");
        }
    }

    [HttpGet("export")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> ExportReports(
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] string? format = "csv")
    {
        try
        {
            if (IsInvalidRange(from, to))
            {
                return BadRequest("The start date must be before or equal to the end date.");
            }

            if (!ExportFormats.TryParse(format, out var exportFormat))
            {
                return BadRequest("Unsupported export format. Supported values are: csv, xlsx, pdf.");
            }

            var employees = await GetFilteredEmployeesAsync(from, to);
            var departments = (await _departmentRepository.GetDepartments()).ToList();

            var fileName = $"reports_export_{DateTime.UtcNow:yyyyMMdd_HHmmss}.{ExportFormats.GetExtension(exportFormat)}";
            var contentType = ExportFormats.GetContentType(exportFormat);

            switch (exportFormat)
            {
                case ExportFormat.Xlsx:
                    var workbook = ExcelExport.BuildReportsWorkbook(
                        BuildDashboardStats(employees, departments),
                        BuildDepartmentSummary(employees, departments),
                        BuildGenderSummary(employees));
                    return File(workbook, contentType, fileName);

                case ExportFormat.Pdf:
                    var document = PdfExport.BuildReportsDocument(
                        BuildDashboardStats(employees, departments),
                        BuildDepartmentSummary(employees, departments),
                        BuildGenderSummary(employees));
                    return File(document, contentType, fileName);

                default:
                    var csv = new StringBuilder();
                    csv.AppendLine("Section,Key,Count");
                    csv.AppendLine($"\"Summary\",\"TotalEmployees\",\"{employees.Count}\"");
                    csv.AppendLine($"\"Summary\",\"TotalDepartments\",\"{departments.Count}\"");

                    foreach (var department in departments)
                    {
                        var count = employees.Count(e => e.DepartmentId == department.DepartmentId);
                        csv.AppendLine($"\"Department\",\"{CsvExport.Escape(department.DepartmentName)}\",\"{count}\"");
                    }

                    foreach (var gender in employees.GroupBy(e => e.Gender).OrderBy(g => g.Key))
                    {
                        csv.AppendLine($"\"Gender\",\"{gender.Key}\",\"{gender.Count()}\"");
                    }

                    return File(CsvExport.ToUtf8Bytes(csv), contentType, fileName);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error exporting reports using format {Format}.", format);
            return StatusCode(StatusCodes.Status500InternalServerError,
                "Error exporting report data.");
        }
    }

    private static DashboardStats BuildDashboardStats(
        IReadOnlyCollection<Employee> employees,
        IReadOnlyCollection<Department> departments)
    {
        return new DashboardStats
        {
            TotalEmployees = employees.Count,
            TotalDepartments = departments.Count,
            DepartmentBreakdown = BuildDepartmentSummary(employees, departments),
            GenderBreakdown = BuildGenderSummary(employees)
        };
    }

    private static List<DepartmentSummary> BuildDepartmentSummary(
        IReadOnlyCollection<Employee> employees,
        IReadOnlyCollection<Department> departments)
    {
        return departments.Select(d => new DepartmentSummary
        {
            DepartmentId = d.DepartmentId,
            DepartmentName = d.DepartmentName,
            EmployeeCount = employees.Count(e => e.DepartmentId == d.DepartmentId)
        }).OrderByDescending(d => d.EmployeeCount).ThenBy(d => d.DepartmentName).ToList();
    }

    private static List<GenderSummary> BuildGenderSummary(IReadOnlyCollection<Employee> employees)
    {
        return employees
            .GroupBy(e => e.Gender)
            .Select(g => new GenderSummary
            {
                Gender = g.Key,
                Count = g.Count()
            })
            .OrderByDescending(g => g.Count)
            .ToList();
    }
}
