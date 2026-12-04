using EmployeeManagement.Api.Data;
using EmployeeManagement.Models;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagement.Api.Services;

public class AuditService : IAuditService
{
    private const int DefaultRetentionDays = 90;

    private readonly AppDbContext _dbContext;
    private readonly IConfiguration _configuration;

    public AuditService(AppDbContext dbContext, IConfiguration configuration)
    {
        _dbContext = dbContext;
        _configuration = configuration;
    }

    private int RetentionDays
    {
        get
        {
            var raw = _configuration["Audit:RetentionDays"];
            return int.TryParse(raw, out var days) && days > 0 ? days : DefaultRetentionDays;
        }
    }

    public async Task LogAsync(string entityType, int entityId, string action, string? details, string? createdBy)
    {
        var log = new AuditLog
        {
            EntityType = entityType,
            EntityId = entityId,
            Action = action,
            Details = details,
            CreatedBy = createdBy,
            CreatedAt = DateTime.UtcNow
        };

        _dbContext.AuditLogs.Add(log);
        await _dbContext.SaveChangesAsync();
    }

    public async Task<List<AuditLog>> GetLogsAsync(string? entityType = null, int? entityId = null, int limit = 100)
    {
        var query = _dbContext.AuditLogs.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(entityType))
        {
            query = query.Where(a => a.EntityType == entityType);
        }

        if (entityId.HasValue)
        {
            query = query.Where(a => a.EntityId == entityId.Value);
        }

        return await query
            .OrderByDescending(a => a.CreatedAt)
            .Take(limit)
            .ToListAsync();
    }

    public async Task<PagedResult<AuditLog>> GetPagedLogsAsync(AuditQueryParameters parameters)
    {
        var pageNumber = parameters.PageNumber < 1 ? 1 : parameters.PageNumber;
        var pageSize = parameters.PageSize < 1 || parameters.PageSize > 200 ? 20 : parameters.PageSize;

        var query = ApplyFilters(_dbContext.AuditLogs.AsNoTracking().AsQueryable(), parameters);

        var totalCount = await query.CountAsync();

        var items = await query
            .OrderByDescending(a => a.CreatedAt)
            .ThenByDescending(a => a.Id)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return new PagedResult<AuditLog>
        {
            Items = items,
            TotalCount = totalCount,
            PageNumber = pageNumber,
            PageSize = pageSize
        };
    }

    public async Task<List<string>> GetDistinctActionsAsync()
    {
        return await _dbContext.AuditLogs
            .AsNoTracking()
            .Select(a => a.Action)
            .Distinct()
            .OrderBy(action => action)
            .ToListAsync();
    }

    public async Task<List<string>> GetDistinctEntityTypesAsync()
    {
        return await _dbContext.AuditLogs
            .AsNoTracking()
            .Select(a => a.EntityType)
            .Distinct()
            .OrderBy(entityType => entityType)
            .ToListAsync();
    }

    public async Task<AuditRetentionInfo> GetRetentionInfoAsync()
    {
        var retentionDays = RetentionDays;

        var oldestEntry = await _dbContext.AuditLogs
            .AsNoTracking()
            .Select(a => (DateTime?)a.CreatedAt)
            .MinAsync();

        var newestEntry = await _dbContext.AuditLogs
            .AsNoTracking()
            .Select(a => (DateTime?)a.CreatedAt)
            .MaxAsync();

        var totalEntries = await _dbContext.AuditLogs.AsNoTracking().CountAsync();

        return new AuditRetentionInfo
        {
            RetentionDays = retentionDays,
            OldestEntry = oldestEntry,
            NewestEntry = newestEntry,
            TotalEntries = totalEntries,
            NextPurgeDue = DateTime.UtcNow.AddDays(1)
        };
    }

    public async Task<int> PurgeExpiredAsync(CancellationToken cancellationToken = default)
    {
        var cutoff = DateTime.UtcNow.AddDays(-RetentionDays);

        var expiredEntries = await _dbContext.AuditLogs
            .Where(a => a.CreatedAt < cutoff)
            .ToListAsync(cancellationToken);

        if (expiredEntries.Count == 0)
        {
            return 0;
        }

        _dbContext.AuditLogs.RemoveRange(expiredEntries);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return expiredEntries.Count;
    }

    private static IQueryable<AuditLog> ApplyFilters(IQueryable<AuditLog> query, AuditQueryParameters parameters)
    {
        if (!string.IsNullOrWhiteSpace(parameters.EntityType))
        {
            var entityType = parameters.EntityType.Trim();
            query = query.Where(a => a.EntityType == entityType);
        }

        if (parameters.EntityId.HasValue)
        {
            query = query.Where(a => a.EntityId == parameters.EntityId.Value);
        }

        if (!string.IsNullOrWhiteSpace(parameters.Action))
        {
            var action = parameters.Action.Trim();
            query = query.Where(a => a.Action == action);
        }

        if (!string.IsNullOrWhiteSpace(parameters.CreatedBy))
        {
            var createdBy = parameters.CreatedBy.Trim();
            query = query.Where(a => a.CreatedBy != null && a.CreatedBy.Contains(createdBy));
        }

        if (parameters.From.HasValue)
        {
            var from = parameters.From.Value.Date;
            query = query.Where(a => a.CreatedAt >= from);
        }

        if (parameters.To.HasValue)
        {
            var toExclusive = parameters.To.Value.Date.AddDays(1);
            query = query.Where(a => a.CreatedAt < toExclusive);
        }

        return query;
    }
}
