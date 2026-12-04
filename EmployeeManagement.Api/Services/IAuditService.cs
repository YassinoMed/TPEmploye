using EmployeeManagement.Api.Data;
using EmployeeManagement.Models;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagement.Api.Services;

/// <summary>
/// Service for writing and reading audit trail entries. Authentication events
/// (sign-in, sign-out, password changes) are journaled alongside business mutations
/// and expired entries are purged according to <c>Audit:RetentionDays</c>.
/// </summary>
public interface IAuditService
{
    Task LogAsync(string entityType, int entityId, string action, string? details, string? createdBy);

    Task<List<AuditLog>> GetLogsAsync(string? entityType = null, int? entityId = null, int limit = 100);

    /// <summary>
    /// Returns a filtered and paginated slice of the audit trail.
    /// </summary>
    Task<PagedResult<AuditLog>> GetPagedLogsAsync(AuditQueryParameters parameters);

    /// <summary>
    /// Returns the distinct actions recorded in the audit trail, sorted alphabetically.
    /// </summary>
    Task<List<string>> GetDistinctActionsAsync();

    /// <summary>
    /// Returns the distinct entity types recorded in the audit trail, sorted alphabetically.
    /// </summary>
    Task<List<string>> GetDistinctEntityTypesAsync();

    /// <summary>
    /// Current retention policy and the boundaries of the stored trail.
    /// </summary>
    Task<AuditRetentionInfo> GetRetentionInfoAsync();

    /// <summary>
    /// Deletes every entry older than the configured retention window and returns
    /// the number of deleted rows.
    /// </summary>
    Task<int> PurgeExpiredAsync(CancellationToken cancellationToken = default);
}
