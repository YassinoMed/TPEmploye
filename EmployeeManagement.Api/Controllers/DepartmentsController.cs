using EmployeeManagement.Api.Data;
using EmployeeManagement.Api.Repositories;
using EmployeeManagement.Api.Services;
using EmployeeManagement.Models;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using System.Text;

namespace EmployeeManagement.Api.Controllers;

[Route("api/v{version:apiVersion}/[controller]")]
[Route("api/[controller]")]
[ApiVersion("1.0")]
[ApiController]
[Authorize(Policy = "UserOrAdmin")]
public class DepartmentsController : ControllerBase
{
    private readonly IDepartmentRepository _departmentRepository;
    private readonly IAuditService _auditService;
    private readonly ILogger<DepartmentsController> _logger;
    private readonly IHttpContextAccessor? _httpContextAccessor;

    public DepartmentsController(
        IDepartmentRepository departmentRepository,
        IAuditService auditService,
        ILogger<DepartmentsController> logger,
        IHttpContextAccessor? httpContextAccessor = null)
    {
        _departmentRepository = departmentRepository;
        _auditService = auditService;
        _logger = logger;
        _httpContextAccessor = httpContextAccessor;
    }

    private string? GetCurrentUsername()
    {
        return _httpContextAccessor?.HttpContext?.User?.FindFirst(ClaimTypes.Name)?.Value;
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<Department>>> GetDepartments()
    {
        try
        {
            return Ok(await _departmentRepository.GetDepartments());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving departments from the database.");
            return StatusCode(StatusCodes.Status500InternalServerError,
                "Error retrieving data from the database.");
        }
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<Department>> GetDepartment(int id)
    {
        try
        {
            var result = await _departmentRepository.GetDepartment(id);
            if (result == null)
            {
                return NotFound($"Department with Id = {id} not found.");
            }

            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving department {DepartmentId}.", id);
            return StatusCode(StatusCodes.Status500InternalServerError,
                "Error retrieving data from the database.");
        }
    }

    [HttpGet("export")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> ExportDepartments([FromQuery] string? format = "csv")
    {
        try
        {
            if (!ExportFormats.TryParse(format, out var exportFormat))
            {
                return BadRequest("Unsupported export format. Supported values are: csv, xlsx, pdf.");
            }

            var departments = (await _departmentRepository.GetDepartments()).ToList();

            var fileName = $"departments_export_{DateTime.UtcNow:yyyyMMdd_HHmmss}.{ExportFormats.GetExtension(exportFormat)}";
            var contentType = ExportFormats.GetContentType(exportFormat);

            switch (exportFormat)
            {
                case ExportFormat.Xlsx:
                    return File(ExcelExport.BuildDepartmentsWorkbook(departments), contentType, fileName);

                case ExportFormat.Pdf:
                    return File(PdfExport.BuildDepartmentsDocument(departments), contentType, fileName);

                default:
                    var csv = new StringBuilder();
                    csv.AppendLine("DepartmentId,DepartmentName,EmployeeCount,CreatedAt");

                    foreach (var department in departments)
                    {
                        csv.AppendLine($"\"{department.DepartmentId}\",\"{CsvExport.Escape(department.DepartmentName)}\",\"{department.EmployeeCount}\",\"{department.CreatedAt:yyyy-MM-dd HH:mm:ss}\"");
                    }

                    return File(CsvExport.ToUtf8Bytes(csv), contentType, fileName);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error exporting departments using format {Format}.", format);
            return StatusCode(StatusCodes.Status500InternalServerError,
                "Error exporting department data.");
        }
    }

    [HttpPost]
    [Authorize(Policy = "AdminOnly")]
    public async Task<ActionResult<Department>> CreateDepartment([FromBody] Department? department)
    {
        try
        {
            if (department == null)
            {
                return BadRequest("Department payload cannot be null.");
            }

            var nameExists = await _departmentRepository.DepartmentNameExists(department.DepartmentName);
            if (nameExists)
            {
                ModelState.AddModelError(nameof(department.DepartmentName),
                    $"A department with the name '{department.DepartmentName}' already exists.");
                return BadRequest(ModelState);
            }

            var currentUser = GetCurrentUsername();
            department.CreatedAt = DateTime.UtcNow;
            department.CreatedBy = currentUser;
            department.UpdatedAt = DateTime.UtcNow;
            department.UpdatedBy = currentUser;

            var createdDepartment = await _departmentRepository.CreateDepartment(department);

            await _auditService.LogAsync(
                "Department",
                createdDepartment.DepartmentId,
                "Created",
                $"Created department '{createdDepartment.DepartmentName}'.",
                currentUser);

            return CreatedAtAction(
                nameof(GetDepartment),
                new { id = createdDepartment.DepartmentId },
                createdDepartment);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueConstraintViolation())
        {
            _logger.LogWarning(ex, "Duplicate department name on create.");
            ModelState.AddModelError(nameof(Department.DepartmentName),
                $"A department with the name '{department?.DepartmentName}' already exists.");
            return Conflict(ModelState);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating department.");
            return StatusCode(StatusCodes.Status500InternalServerError,
                "Error creating department record.");
        }
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<ActionResult<Department>> UpdateDepartment(int id, [FromBody] Department? department)
    {
        try
        {
            if (department == null)
            {
                return BadRequest("Department payload cannot be null.");
            }

            if (id != department.DepartmentId)
            {
                return BadRequest("Department ID mismatch.");
            }

            var nameExists = await _departmentRepository.DepartmentNameExists(department.DepartmentName, department.DepartmentId);
            if (nameExists)
            {
                ModelState.AddModelError(nameof(department.DepartmentName),
                    $"A department with the name '{department.DepartmentName}' already exists.");
                return BadRequest(ModelState);
            }

            var currentUser = GetCurrentUsername();
            department.UpdatedAt = DateTime.UtcNow;
            department.UpdatedBy = currentUser;

            var updatedDepartment = await _departmentRepository.UpdateDepartment(department);
            if (updatedDepartment == null)
            {
                return NotFound($"Department with Id = {id} not found.");
            }

            await _auditService.LogAsync(
                "Department",
                updatedDepartment.DepartmentId,
                "Updated",
                $"Updated department '{updatedDepartment.DepartmentName}'.",
                currentUser);

            return Ok(updatedDepartment);
        }
        catch (DepartmentConcurrencyException ex)
        {
            _logger.LogWarning(ex,
                "Concurrent update detected for department {DepartmentId}.", id);
            return Conflict(new
            {
                error = "This department was modified by another user. Reload the record and apply your changes again.",
                currentVersion = ex.CurrentVersion
            });
        }
        catch (DbUpdateException ex) when (ex.IsUniqueConstraintViolation())
        {
            _logger.LogWarning(ex, "Duplicate department name on update.");
            ModelState.AddModelError(nameof(Department.DepartmentName),
                $"A department with the name '{department?.DepartmentName}' already exists.");
            return Conflict(ModelState);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating department {DepartmentId}.", id);
            return StatusCode(StatusCodes.Status500InternalServerError,
                "Error updating department record.");
        }
    }

    [HttpDelete("{id:int}")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<ActionResult<Department>> DeleteDepartment(int id)
    {
        try
        {
            var existing = await _departmentRepository.GetDepartment(id);
            if (existing == null)
            {
                return NotFound($"Department with Id = {id} not found.");
            }

            var isReferenced = await _departmentRepository.IsDepartmentReferencedByAnyEmployee(id);
            if (isReferenced)
            {
                return BadRequest($"Cannot delete department '{existing.DepartmentName}' because it is assigned to one or more employees.");
            }

            var currentUser = GetCurrentUsername();
            var deleted = await _departmentRepository.DeleteDepartment(id);
            if (!deleted)
            {
                return NotFound($"Department with Id = {id} not found.");
            }

            await _auditService.LogAsync(
                "Department",
                id,
                "Deleted",
                $"Deleted department '{existing.DepartmentName}'.",
                currentUser);

            return Ok(existing);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting department {DepartmentId}.", id);
            return StatusCode(StatusCodes.Status500InternalServerError,
                "Error deleting department record.");
        }
    }
}
