using EmployeeManagement.Api.Services;
using EmployeeManagement.Models;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Text;

namespace EmployeeManagement.Api.Controllers;

[Route("api/v{version:apiVersion}/audit")]
[Route("api/audit")]
[ApiVersion("1.0")]
[ApiController]
[Authorize(Policy = "AdminOnly")]
public class AuditController : ControllerBase
{
    private readonly IAuditService _auditService;
    private readonly ILogger<AuditController> _logger;

    public AuditController(IAuditService auditService, ILogger<AuditController> logger)
    {
        _auditService = auditService;
        _logger = logger;
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<AuditLog>>> GetLogs(
        [FromQuery] string? entityType,
        [FromQuery] int? entityId,
        [FromQuery] int limit = 100)
    {
        try
        {
            var logs = await _auditService.GetLogsAsync(entityType, entityId, limit);
            return Ok(logs);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving audit logs.");
            return StatusCode(StatusCodes.Status500InternalServerError,
                "Error retrieving audit logs.");
        }
    }

    /// <summary>
    /// Returns a filtered and paginated slice of the audit trail.
    /// </summary>
    [HttpGet("paged")]
    public async Task<ActionResult<PagedResult<AuditLog>>> GetPagedLogs(
        [FromQuery] string? entityType,
        [FromQuery] int? entityId,
        [FromQuery] string? action,
        [FromQuery] string? createdBy,
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20)
    {
        try
        {
            if (from.HasValue && to.HasValue && from.Value.Date > to.Value.Date)
            {
                return BadRequest("The start date must be before or equal to the end date.");
            }

            var parameters = new AuditQueryParameters
            {
                EntityType = entityType,
                EntityId = entityId,
                Action = action,
                CreatedBy = createdBy,
                From = from,
                To = to,
                PageNumber = pageNumber,
                PageSize = pageSize
            };

            var result = await _auditService.GetPagedLogsAsync(parameters);
            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving paginated audit logs.");
            return StatusCode(StatusCodes.Status500InternalServerError,
                "Error retrieving audit logs.");
        }
    }

    /// <summary>
    /// Returns the distinct actions and entity types available for filtering.
    /// </summary>
    [HttpGet("filters")]
    public async Task<ActionResult<AuditFilters>> GetFilters()
    {
        try
        {
            var actions = await _auditService.GetDistinctActionsAsync();
            var entityTypes = await _auditService.GetDistinctEntityTypesAsync();
            return Ok(new AuditFilters { Actions = actions, EntityTypes = entityTypes });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving audit filters.");
            return StatusCode(StatusCodes.Status500InternalServerError,
                "Error retrieving audit filters.");
        }
    }

    /// <summary>
    /// Returns the configured retention window and the current trail boundaries.
    /// </summary>
    [HttpGet("retention")]
    public async Task<ActionResult<AuditRetentionInfo>> GetRetention()
    {
        try
        {
            var info = await _auditService.GetRetentionInfoAsync();
            return Ok(info);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving audit retention information.");
            return StatusCode(StatusCodes.Status500InternalServerError,
                "Error retrieving audit retention information.");
        }
    }

    /// <summary>
    /// Purges audit entries older than the configured retention window.
    /// </summary>
    [HttpPost("retention/purge")]
    public async Task<ActionResult<AuditRetentionInfo>> PurgeExpired()
    {
        try
        {
            var removed = await _auditService.PurgeExpiredAsync();
            var info = await _auditService.GetRetentionInfoAsync();

            return Ok(new
            {
                removed,
                retention = info
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error purging expired audit entries.");
            return StatusCode(StatusCodes.Status500InternalServerError,
                "Error purging expired audit entries.");
        }
    }

    /// <summary>
    /// Exports the audit entries matching the supplied filters as a CSV file.
    /// </summary>
    [HttpGet("export")]
    public async Task<IActionResult> ExportLogs(
        [FromQuery] string? entityType,
        [FromQuery] int? entityId,
        [FromQuery] string? action,
        [FromQuery] string? createdBy,
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to)
    {
        try
        {
            if (from.HasValue && to.HasValue && from.Value.Date > to.Value.Date)
            {
                return BadRequest("The start date must be before or equal to the end date.");
            }

            var parameters = new AuditQueryParameters
            {
                EntityType = entityType,
                EntityId = entityId,
                Action = action,
                CreatedBy = createdBy,
                From = from,
                To = to,
                PageNumber = 1,
                PageSize = 200
            };

            var result = await _auditService.GetPagedLogsAsync(parameters);

            var csv = new StringBuilder();
            csv.AppendLine("Id,CreatedAt,EntityType,EntityId,Action,CreatedBy,Details");

            foreach (var log in result.Items)
            {
                csv.AppendLine($"\"{log.Id}\",\"{log.CreatedAt:yyyy-MM-dd HH:mm:ss}\",\"{CsvExport.Escape(log.EntityType)}\",\"{log.EntityId}\",\"{CsvExport.Escape(log.Action)}\",\"{CsvExport.Escape(log.CreatedBy)}\",\"{CsvExport.Escape(log.Details)}\"");
            }

            var fileName = $"audit_export_{DateTime.UtcNow:yyyyMMdd_HHmmss}.csv";
            return File(CsvExport.ToUtf8Bytes(csv), "text/csv", fileName);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error exporting audit logs.");
            return StatusCode(StatusCodes.Status500InternalServerError,
                "Error exporting audit logs.");
        }
    }


    [HttpGet("employee/{employeeId}")]
    public async Task<ActionResult<IEnumerable<AuditLog>>> GetEmployeeLogs(int employeeId, [FromQuery] int limit = 100)
    {
        try
        {
            var logs = await _auditService.GetLogsAsync("Employee", employeeId, limit);
            return Ok(logs);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving audit logs for employee {EmployeeId}.", employeeId);
            return StatusCode(StatusCodes.Status500InternalServerError,
                "Error retrieving audit logs.");
        }
    }

    [HttpGet("department/{departmentId}")]
    public async Task<ActionResult<IEnumerable<AuditLog>>> GetDepartmentLogs(int departmentId, [FromQuery] int limit = 100)
    {
        try
        {
            var logs = await _auditService.GetLogsAsync("Department", departmentId, limit);
            return Ok(logs);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving audit logs for department {DepartmentId}.", departmentId);
            return StatusCode(StatusCodes.Status500InternalServerError,
                "Error retrieving audit logs.");
        }
    }
}
