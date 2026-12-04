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
public class EmployeesController : ControllerBase
{
    private readonly IEmployeeRepository _employeeRepository;
    private readonly IDepartmentRepository _departmentRepository;
    private readonly IEmployeePhotoService _photoService;
    private readonly IAuditService _auditService;
    private readonly ILogger<EmployeesController> _logger;
    private readonly IHttpContextAccessor? _httpContextAccessor;

    public EmployeesController(
        IEmployeeRepository employeeRepository,
        IDepartmentRepository departmentRepository,
        IEmployeePhotoService photoService,
        IAuditService auditService,
        ILogger<EmployeesController> logger,
        IHttpContextAccessor? httpContextAccessor = null)
    {
        _employeeRepository = employeeRepository;
        _departmentRepository = departmentRepository;
        _photoService = photoService;
        _auditService = auditService;
        _logger = logger;
        _httpContextAccessor = httpContextAccessor;
    }

    private string? GetCurrentUsername()
    {
        return _httpContextAccessor?.HttpContext?.User?.FindFirst(ClaimTypes.Name)?.Value;
    }

    [HttpGet]
    public async Task<ActionResult<PagedResult<Employee>>> GetEmployees(
        [FromQuery] string? searchTerm,
        [FromQuery] int? departmentId,
        [FromQuery] string? sortBy,
        [FromQuery] string? sortDirection,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 10)
    {
        try
        {
            var parameters = new EmployeeQueryParameters
            {
                SearchTerm = searchTerm,
                DepartmentId = departmentId,
                SortBy = sortBy,
                SortDirection = sortDirection,
                PageNumber = pageNumber < 1 ? 1 : pageNumber,
                PageSize = pageSize < 1 || pageSize > 100 ? 10 : pageSize
            };

            var result = await _employeeRepository.GetEmployees(parameters);
            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving employees from the database.");
            return StatusCode(StatusCodes.Status500InternalServerError,
                "Error retrieving data from the database.");
        }
    }

    [HttpGet("email-exists")]
    public async Task<ActionResult<bool>> EmailExists(
        [FromQuery] string email,
        [FromQuery] int? excludingEmployeeId)
    {
        try
        {
            var exists = await _employeeRepository.EmailExists(email, excludingEmployeeId);
            return Ok(exists);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error checking email uniqueness.");
            return StatusCode(StatusCodes.Status500InternalServerError,
                "Error checking email uniqueness.");
        }
    }

    [HttpGet("export")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> ExportEmployees(
        [FromQuery] string? searchTerm,
        [FromQuery] int? departmentId,
        [FromQuery] string? sortBy,
        [FromQuery] string? sortDirection,
        [FromQuery] string? format = "csv")
    {
        try
        {
            if (!ExportFormats.TryParse(format, out var exportFormat))
            {
                return BadRequest("Unsupported export format. Supported values are: csv, xlsx, pdf.");
            }

            var parameters = new EmployeeQueryParameters
            {
                SearchTerm = searchTerm,
                DepartmentId = departmentId,
                SortBy = sortBy,
                SortDirection = sortDirection,
                PageNumber = 1,
                PageSize = int.MaxValue
            };

            var employees = (await _employeeRepository.GetEmployeesForExport(parameters)).ToList();

            var fileName = $"employees_export_{DateTime.UtcNow:yyyyMMdd_HHmmss}.{ExportFormats.GetExtension(exportFormat)}";
            var contentType = ExportFormats.GetContentType(exportFormat);

            switch (exportFormat)
            {
                case ExportFormat.Xlsx:
                    return File(ExcelExport.BuildEmployeesWorkbook(employees), contentType, fileName);

                case ExportFormat.Pdf:
                    return File(PdfExport.BuildEmployeesDocument(employees), contentType, fileName);

                default:
                    var csv = new StringBuilder();
                    csv.AppendLine("EmployeeId,FirstName,LastName,Email,DateOfBirth,Gender,DepartmentId,DepartmentName,PhotoPath");

                    foreach (var e in employees)
                    {
                        csv.AppendLine($"\"{e.EmployeeId}\",\"{CsvExport.Escape(e.FirstName)}\",\"{CsvExport.Escape(e.LastName)}\",\"{CsvExport.Escape(e.Email)}\",\"{e.DateOfBirth:yyyy-MM-dd}\",\"{e.Gender}\",\"{e.DepartmentId}\",\"{CsvExport.Escape(e.Department?.DepartmentName ?? string.Empty)}\",\"{CsvExport.Escape(e.PhotoPath)}\"");
                    }

                    return File(CsvExport.ToUtf8Bytes(csv), contentType, fileName);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error exporting employees using format {Format}.", format);
            return StatusCode(StatusCodes.Status500InternalServerError,
                "Error exporting employee data.");
        }
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<Employee>> GetEmployee(int id)
    {
        try
        {
            var result = await _employeeRepository.GetEmployee(id);
            if (result == null)
            {
                return NotFound($"Employee with Id = {id} not found.");
            }

            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving employee {EmployeeId}.", id);
            return StatusCode(StatusCodes.Status500InternalServerError,
                "Error retrieving data from the database.");
        }
    }

    [HttpGet("trash")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<ActionResult<IEnumerable<Employee>>> GetDeletedEmployees()
    {
        try
        {
            var deleted = await _employeeRepository.GetDeletedEmployees();
            return Ok(deleted);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving the employee trash.");
            return StatusCode(StatusCodes.Status500InternalServerError,
                "Error retrieving deleted employees.");
        }
    }

    [HttpPost("{id:int}/restore")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<ActionResult<Employee>> RestoreEmployee(int id)
    {
        try
        {
            var restored = await _employeeRepository.RestoreEmployee(id);
            if (restored == null)
            {
                return NotFound($"No deleted employee with Id = {id} was found.");
            }

            await _auditService.LogAsync(
                "Employee",
                id,
                "Restored",
                $"Restored employee '{restored.FirstName} {restored.LastName}' from the trash.",
                GetCurrentUsername());

            return Ok(restored);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueConstraintViolation())
        {
            _logger.LogWarning(ex, "Restore failed because the email is already used by an active employee.");
            return Conflict(new
            {
                error = "An active employee already uses this email address. Update that record before restoring."
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error restoring employee {EmployeeId}.", id);
            return StatusCode(StatusCodes.Status500InternalServerError,
                "Error restoring employee record.");
        }
    }

    [HttpDelete("{id:int}/purge")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> PurgeEmployee(int id)
    {
        try
        {
            var purged = await _employeeRepository.PurgeEmployee(id);
            if (purged == null)
            {
                return NotFound($"No deleted employee with Id = {id} was found.");
            }

            await _auditService.LogAsync(
                "Employee",
                id,
                "Purged",
                $"Permanently deleted employee '{purged.FirstName} {purged.LastName}' from the trash.",
                GetCurrentUsername());

            DeletePhotoFiles(purged);

            return Ok(new { Message = "Employee permanently deleted." });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error purging employee {EmployeeId}.", id);
            return StatusCode(StatusCodes.Status500InternalServerError,
                "Error permanently deleting employee record.");
        }
    }

    [HttpPost("trash/empty")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> EmptyTrash()
    {
        try
        {
            var deleted = await _employeeRepository.GetDeletedEmployees();

            foreach (var employee in deleted)
            {
                var purged = await _employeeRepository.PurgeEmployee(employee.EmployeeId);
                if (purged != null)
                {
                    DeletePhotoFiles(purged);
                }
            }

            await _auditService.LogAsync(
                "Employee",
                0,
                "TrashEmptied",
                $"Permanently deleted {deleted.Count} employee(s) from the trash.",
                GetCurrentUsername());

            return Ok(new { Message = $"The trash was emptied ({deleted.Count} record(s))." });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error emptying the employee trash.");
            return StatusCode(StatusCodes.Status500InternalServerError,
                "Error emptying the trash.");
        }
    }

    [HttpPost("photos/cleanup-orphans")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> CleanupOrphanedPhotos()
    {
        try
        {
            var referenced = await _employeeRepository.GetReferencedPhotoPaths();
            var removed = _photoService.RemoveOrphanedFiles(referenced);

            await _auditService.LogAsync(
                "Employee",
                0,
                "PhotosCleaned",
                $"Removed {removed} orphaned photo file(s).",
                GetCurrentUsername());

            return Ok(new { Message = $"Removed {removed} orphaned photo file(s)." });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error cleaning up orphaned photos.");
            return StatusCode(StatusCodes.Status500InternalServerError,
                "Error cleaning up orphaned photos.");
        }
    }

    [HttpPost]
    [Authorize(Policy = "AdminOnly")]
    public async Task<ActionResult<Employee>> CreateEmployee([FromBody] Employee? employee)
    {
        try
        {
            if (employee == null)
            {
                return BadRequest("Employee payload cannot be null.");
            }

            var department = await _departmentRepository.GetDepartment(employee.DepartmentId);
            if (department == null)
            {
                ModelState.AddModelError(nameof(employee.DepartmentId),
                    $"Department with Id = {employee.DepartmentId} does not exist.");
                return BadRequest(ModelState);
            }

            var emailExists = await _employeeRepository.EmailExists(employee.Email);
            if (emailExists)
            {
                ModelState.AddModelError(nameof(employee.Email),
                    $"An employee with email '{employee.Email}' already exists.");
                return BadRequest(ModelState);
            }

            var currentUser = GetCurrentUsername();
            employee.CreatedAt = DateTime.UtcNow;
            employee.CreatedBy = currentUser;
            employee.UpdatedAt = DateTime.UtcNow;
            employee.UpdatedBy = currentUser;

            var createdEmployee = await _employeeRepository.AddEmployee(employee);

            await _auditService.LogAsync(
                "Employee",
                createdEmployee.EmployeeId,
                "Created",
                $"Created employee '{createdEmployee.FirstName} {createdEmployee.LastName}' (email: {createdEmployee.Email})",
                currentUser);

            return CreatedAtAction(
                nameof(GetEmployee),
                new { id = createdEmployee.EmployeeId },
                createdEmployee);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueConstraintViolation())
        {
            _logger.LogWarning(ex, "Duplicate employee email on create.");
            ModelState.AddModelError(nameof(Employee.Email),
                $"An employee with email '{employee?.Email}' already exists.");
            return Conflict(ModelState);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating employee.");
            return StatusCode(StatusCodes.Status500InternalServerError,
                "Error creating employee record.");
        }
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<ActionResult<Employee>> UpdateEmployee(int id, [FromBody] Employee? employee)
    {
        try
        {
            if (employee == null)
            {
                return BadRequest("Employee payload cannot be null.");
            }

            if (id != employee.EmployeeId)
            {
                return BadRequest("Employee ID mismatch.");
            }

            var department = await _departmentRepository.GetDepartment(employee.DepartmentId);
            if (department == null)
            {
                ModelState.AddModelError(nameof(employee.DepartmentId),
                    $"Department with Id = {employee.DepartmentId} does not exist.");
                return BadRequest(ModelState);
            }

            var emailExists = await _employeeRepository.EmailExists(employee.Email, employee.EmployeeId);
            if (emailExists)
            {
                ModelState.AddModelError(nameof(employee.Email),
                    $"An employee with email '{employee.Email}' already exists.");
                return BadRequest(ModelState);
            }

            var currentUser = GetCurrentUsername();
            employee.UpdatedAt = DateTime.UtcNow;
            employee.UpdatedBy = currentUser;

            var updatedEmployee = await _employeeRepository.UpdateEmployee(employee);
            if (updatedEmployee == null)
            {
                return NotFound($"Employee with Id = {id} not found.");
            }

            await _auditService.LogAsync(
                "Employee",
                updatedEmployee.EmployeeId,
                "Updated",
                $"Updated employee '{updatedEmployee.FirstName} {updatedEmployee.LastName}'",
                currentUser);

            return Ok(updatedEmployee);
        }
        catch (EmployeeConcurrencyException ex)
        {
            _logger.LogWarning(ex,
                "Concurrent update detected for employee {EmployeeId}.", id);
            return Conflict(new
            {
                error = "This employee was modified by another user. Reload the record and apply your changes again.",
                currentVersion = ex.CurrentVersion
            });
        }
        catch (DbUpdateException ex) when (ex.IsUniqueConstraintViolation())
        {
            _logger.LogWarning(ex, "Duplicate employee email on update.");
            ModelState.AddModelError(nameof(Employee.Email),
                $"An employee with email '{employee?.Email}' already exists.");
            return Conflict(ModelState);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating employee {EmployeeId}.", id);
            return StatusCode(StatusCodes.Status500InternalServerError,
                "Error updating employee record.");
        }
    }

    [HttpPost("{id:int}/photo")]
    [RequestSizeLimit(3 * 1024 * 1024)]
    [Authorize(Policy = "AdminOnly")]
    public async Task<ActionResult<Employee>> UploadPhoto(int id, IFormFile? file, CancellationToken cancellationToken)
    {
        string? savedPhotoPath = null;
        string? savedThumbnailPath = null;
        try
        {
            var existingEmployee = await _employeeRepository.GetEmployee(id);
            if (existingEmployee == null)
            {
                return NotFound($"Employee with Id = {id} not found.");
            }

            var oldPhotoPath = existingEmployee.PhotoPath;
            var oldThumbnailPath = existingEmployee.PhotoThumbnailPath;

            var saveResult = await _photoService.SaveValidatedPhotoAsync(file, cancellationToken);
            if (!saveResult.Success || string.IsNullOrWhiteSpace(saveResult.RelativePath))
            {
                return BadRequest(saveResult.ErrorMessage ?? "Invalid image upload.");
            }

            savedPhotoPath = saveResult.RelativePath;
            savedThumbnailPath = saveResult.ThumbnailPath;

            var currentUser = GetCurrentUsername();
            var updatedEmployee = await _employeeRepository.UpdateEmployeePhoto(id, savedPhotoPath, savedThumbnailPath);
            if (updatedEmployee == null)
            {
                _photoService.DeleteManagedPhotoFile(savedPhotoPath);
                _photoService.DeleteManagedPhotoFile(savedThumbnailPath);
                return NotFound($"Employee with Id = {id} not found.");
            }

            await _auditService.LogAsync(
                "Employee",
                id,
                "PhotoUploaded",
                $"Uploaded profile photo for employee {id}.",
                currentUser);

            // Delete previous uploaded photo only after successful DB save and when unreferenced by others.
            if (!string.Equals(oldPhotoPath, savedPhotoPath, StringComparison.OrdinalIgnoreCase)
                && _photoService.IsManagedUploadPath(oldPhotoPath)
                && !await _employeeRepository.IsPhotoReferencedByAnyEmployee(oldPhotoPath))
            {
                _photoService.DeleteManagedPhotoFile(oldPhotoPath);
            }

            if (!string.IsNullOrWhiteSpace(oldThumbnailPath)
                && !string.Equals(oldThumbnailPath, savedThumbnailPath, StringComparison.OrdinalIgnoreCase)
                && !await _employeeRepository.IsPhotoReferencedByAnyEmployee(oldThumbnailPath))
            {
                _photoService.DeleteManagedPhotoFile(oldThumbnailPath);
            }

            return Ok(updatedEmployee);
        }
        catch (Exception ex)
        {
            if (!string.IsNullOrWhiteSpace(savedPhotoPath))
            {
                _photoService.DeleteManagedPhotoFile(savedPhotoPath);
            }

            if (!string.IsNullOrWhiteSpace(savedThumbnailPath))
            {
                _photoService.DeleteManagedPhotoFile(savedThumbnailPath);
            }

            _logger.LogError(ex, "Error uploading profile photo for employee {EmployeeId}.", id);
            return StatusCode(StatusCodes.Status500InternalServerError,
                "Error uploading employee profile photo.");
        }
    }

    [HttpDelete("{id:int}/photo")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<ActionResult<Employee>> DeletePhoto(int id)
    {
        try
        {
            var existingEmployee = await _employeeRepository.GetEmployee(id);
            if (existingEmployee == null)
            {
                return NotFound($"Employee with Id = {id} not found.");
            }

            var oldPhotoPath = existingEmployee.PhotoPath;
            var oldThumbnailPath = existingEmployee.PhotoThumbnailPath;
            var currentUser = GetCurrentUsername();
            var updatedEmployee = await _employeeRepository.UpdateEmployeePhoto(id, _photoService.DefaultAvatarPath, null);
            if (updatedEmployee == null)
            {
                return NotFound($"Employee with Id = {id} not found.");
            }

            await _auditService.LogAsync(
                "Employee",
                id,
                "PhotoDeleted",
                $"Deleted profile photo for employee {id}.",
                currentUser);

            if (_photoService.IsManagedUploadPath(oldPhotoPath)
                && !await _employeeRepository.IsPhotoReferencedByAnyEmployee(oldPhotoPath))
            {
                _photoService.DeleteManagedPhotoFile(oldPhotoPath);
            }

            if (!string.IsNullOrWhiteSpace(oldThumbnailPath)
                && !await _employeeRepository.IsPhotoReferencedByAnyEmployee(oldThumbnailPath))
            {
                _photoService.DeleteManagedPhotoFile(oldThumbnailPath);
            }

            return Ok(updatedEmployee);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting profile photo for employee {EmployeeId}.", id);
            return StatusCode(StatusCodes.Status500InternalServerError,
                "Error deleting employee profile photo.");
        }
    }

    [HttpDelete("{id:int}")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<ActionResult<Employee>> DeleteEmployee(int id)
    {
        try
        {
            var currentUser = GetCurrentUsername();
            var deletedEmployee = await _employeeRepository.DeleteEmployee(id);
            if (deletedEmployee == null)
            {
                return NotFound($"Employee with Id = {id} not found.");
            }

            await _auditService.LogAsync(
                "Employee",
                id,
                "Deleted",
                $"Moved employee '{deletedEmployee.FirstName} {deletedEmployee.LastName}' to the trash.",
                currentUser);

            // The photo files are kept so the record can be restored from the trash.
            return Ok(new
            {
                Message = "Employee moved to the trash.",
                EmployeeId = deletedEmployee.EmployeeId,
                DeletedAt = deletedEmployee.DeletedAt
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting employee {EmployeeId}.", id);
            return StatusCode(StatusCodes.Status500InternalServerError,
                "Error deleting employee record.");
        }
    }

    private void DeletePhotoFiles(Employee employee)
    {
        if (_photoService.IsManagedUploadPath(employee.PhotoPath))
        {
            _photoService.DeleteManagedPhotoFile(employee.PhotoPath);
        }

        if (!string.IsNullOrWhiteSpace(employee.PhotoThumbnailPath)
            && _photoService.IsManagedUploadPath(employee.PhotoThumbnailPath))
        {
            _photoService.DeleteManagedPhotoFile(employee.PhotoThumbnailPath);
        }
    }
}
