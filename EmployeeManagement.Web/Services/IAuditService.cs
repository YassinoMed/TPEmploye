using EmployeeManagement.Models;

namespace EmployeeManagement.Web.Services;

public interface IAuditService
{
    Task<PagedResult<AuditLog>> GetAuditLogsAsync(AuditQueryParameters parameters);

    Task<AuditFilters> GetFiltersAsync();

    Task<byte[]> ExportAuditLogsAsync(AuditQueryParameters parameters);
}
