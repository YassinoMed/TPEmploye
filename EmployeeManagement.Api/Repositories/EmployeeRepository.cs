using EmployeeManagement.Api.Data;
using EmployeeManagement.Models;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagement.Api.Repositories;

public class EmployeeRepository : IEmployeeRepository
{
    private readonly AppDbContext _appDbContext;

    public EmployeeRepository(AppDbContext appDbContext)
    {
        _appDbContext = appDbContext;
    }

    public async Task<PagedResult<Employee>> GetEmployees(EmployeeQueryParameters parameters)
    {
        var query = BuildQuery(parameters);
        var totalCount = await query.CountAsync();

        var items = await ApplySorting(query, parameters)
            .Skip((parameters.PageNumber - 1) * parameters.PageSize)
            .Take(parameters.PageSize)
            .ToListAsync();

        await FillDepartmentCountsAsync(items);

        return new PagedResult<Employee>
        {
            Items = items,
            TotalCount = totalCount,
            PageNumber = parameters.PageNumber,
            PageSize = parameters.PageSize
        };
    }

    /// <summary>
    /// Fills the computed headcount of the navigation property so the client always
    /// receives a consistent number next to the department name.
    /// </summary>
    private async Task FillDepartmentCountsAsync(IEnumerable<Employee> employees)
    {
        var list = employees.ToList();
        if (list.Count == 0)
        {
            return;
        }

        var departmentIds = list
            .Select(e => e.DepartmentId)
            .Where(id => id > 0)
            .Distinct()
            .ToList();

        if (departmentIds.Count == 0)
        {
            return;
        }

        var counts = await _appDbContext.Employees
            .AsNoTracking()
            .Where(e => !e.IsDeleted && departmentIds.Contains(e.DepartmentId))
            .GroupBy(e => e.DepartmentId)
            .Select(g => new { DepartmentId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.DepartmentId, x => x.Count);

        foreach (var employee in list)
        {
            if (employee.Department != null)
            {
                employee.Department.EmployeeCount = counts.GetValueOrDefault(employee.DepartmentId);
            }
        }
    }

    private IQueryable<Employee> BuildQuery(EmployeeQueryParameters parameters)
    {
        var query = _appDbContext.Employees
            .AsNoTracking()
            .Include(e => e.Department)
            .Where(e => !e.IsDeleted)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(parameters.SearchTerm))
        {
            var term = parameters.SearchTerm.Trim().ToLower();
            query = query.Where(e =>
                e.FirstName.ToLower().Contains(term)
                || e.LastName.ToLower().Contains(term)
                || e.Email.ToLower().Contains(term));
        }

        if (parameters.DepartmentId.HasValue && parameters.DepartmentId.Value > 0)
        {
            query = query.Where(e => e.DepartmentId == parameters.DepartmentId.Value);
        }

        return query;
    }

    private static IQueryable<Employee> ApplySorting(
        IQueryable<Employee> query,
        EmployeeQueryParameters parameters)
    {
        var descending = string.Equals(parameters.SortDirection, "desc", StringComparison.OrdinalIgnoreCase);
        var sortBy = parameters.SortBy?.Trim().ToLowerInvariant();

        IOrderedQueryable<Employee> ordered = sortBy switch
        {
            "name" => descending
                ? query.OrderByDescending(e => e.FirstName).ThenByDescending(e => e.LastName)
                : query.OrderBy(e => e.FirstName).ThenBy(e => e.LastName),
            "email" => descending
                ? query.OrderByDescending(e => e.Email)
                : query.OrderBy(e => e.Email),
            "dateofbirth" or "date" => descending
                ? query.OrderByDescending(e => e.DateOfBirth)
                : query.OrderBy(e => e.DateOfBirth),
            "department" => descending
                ? query.OrderByDescending(e => e.Department!.DepartmentName)
                : query.OrderBy(e => e.Department!.DepartmentName),
            "id" => descending
                ? query.OrderByDescending(e => e.EmployeeId)
                : query.OrderBy(e => e.EmployeeId),
            _ => query.OrderBy(e => e.EmployeeId)
        };

        // Stable tie-breaker so pagination never repeats or skips rows.
        return sortBy is "id" or null
            ? ordered
            : ordered.ThenBy(e => e.EmployeeId);
    }

    public async Task<bool> EmailExists(string email, int? excludingEmployeeId = null)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return false;
        }

        var normalized = email.Trim().ToLower();

        var query = _appDbContext.Employees
            .AsNoTracking()
            .Where(e => !e.IsDeleted && e.Email.Trim().ToLower() == normalized);

        if (excludingEmployeeId.HasValue)
        {
            query = query.Where(e => e.EmployeeId != excludingEmployeeId.Value);
        }

        return await query.AnyAsync();
    }

    public async Task<IEnumerable<Employee>> GetEmployeesForExport(EmployeeQueryParameters parameters)
    {
        var query = BuildQuery(parameters);
        var employees = await ApplySorting(query, parameters).ToListAsync();
        await FillDepartmentCountsAsync(employees);
        return employees;
    }

    public async Task<Employee?> GetEmployee(int employeeId)
    {
        var employee = await _appDbContext.Employees
            .AsNoTracking()
            .Include(e => e.Department)
            .FirstOrDefaultAsync(e => e.EmployeeId == employeeId && !e.IsDeleted);

        if (employee != null)
        {
            await FillDepartmentCountsAsync(new[] { employee });
        }

        return employee;
    }

    public async Task<Employee> AddEmployee(Employee employee)
    {
        // Prevent EF Core from attempting to insert a detached navigation entity.
        employee.Department = null;

        if (string.IsNullOrWhiteSpace(employee.PhotoPath))
        {
            employee.PhotoPath = "images/avatar-default.svg";
        }

        var result = await _appDbContext.Employees.AddAsync(employee);
        await _appDbContext.SaveChangesAsync();

        return (await GetEmployee(result.Entity.EmployeeId))!;
    }

    public async Task<Employee?> UpdateEmployee(Employee employee)
    {
        var existing = await _appDbContext.Employees
            .FirstOrDefaultAsync(e => e.EmployeeId == employee.EmployeeId && !e.IsDeleted);

        if (existing == null)
        {
            return null;
        }

        // Optimistic concurrency: reject the update when the client worked on an
        // outdated version of the record.
        if (employee.Version > 0 && employee.Version != existing.Version)
        {
            throw new EmployeeConcurrencyException(
                employee.EmployeeId,
                existing.Version,
                employee.Version);
        }

        existing.FirstName = employee.FirstName;
        existing.LastName = employee.LastName;
        existing.Email = employee.Email;
        existing.DateOfBirth = employee.DateOfBirth;
        existing.Gender = employee.Gender;
        existing.DepartmentId = employee.DepartmentId;
        existing.PhotoPath = string.IsNullOrWhiteSpace(employee.PhotoPath)
            ? existing.PhotoPath
            : employee.PhotoPath;
        existing.PhotoThumbnailPath = string.IsNullOrWhiteSpace(employee.PhotoThumbnailPath)
            ? existing.PhotoThumbnailPath
            : employee.PhotoThumbnailPath;

        await _appDbContext.SaveChangesAsync();

        return await GetEmployee(existing.EmployeeId);
    }

    public async Task<Employee?> UpdateEmployeePhoto(int employeeId, string photoPath, string? thumbnailPath = null)
    {
        var existing = await _appDbContext.Employees
            .FirstOrDefaultAsync(e => e.EmployeeId == employeeId && !e.IsDeleted);

        if (existing == null)
        {
            return null;
        }

        existing.PhotoPath = photoPath;
        existing.PhotoThumbnailPath = thumbnailPath;
        await _appDbContext.SaveChangesAsync();

        return await GetEmployee(existing.EmployeeId);
    }

    public async Task<bool> IsPhotoReferencedByAnyEmployee(string photoPath, int? excludingEmployeeId = null)
    {
        if (string.IsNullOrWhiteSpace(photoPath))
        {
            return false;
        }

        return await _appDbContext.Employees
            .AsNoTracking()
            .AnyAsync(e => (e.PhotoPath == photoPath || e.PhotoThumbnailPath == photoPath)
                           && (!excludingEmployeeId.HasValue || e.EmployeeId != excludingEmployeeId.Value));
    }

    public async Task<Employee?> DeleteEmployee(int employeeId)
    {
        var existing = await _appDbContext.Employees
            .Include(e => e.Department)
            .FirstOrDefaultAsync(e => e.EmployeeId == employeeId && !e.IsDeleted);

        if (existing == null)
        {
            return null;
        }

        // Soft delete: the row is kept so the record can be restored from the trash.
        existing.IsDeleted = true;
        existing.DeletedAt = DateTime.UtcNow;
        await _appDbContext.SaveChangesAsync();

        return existing;
    }

    public async Task<IReadOnlyList<Employee>> GetDeletedEmployees()
    {
        return await _appDbContext.Employees
            .AsNoTracking()
            .Include(e => e.Department)
            .Where(e => e.IsDeleted)
            .OrderByDescending(e => e.DeletedAt)
            .ToListAsync();
    }

    public async Task<Employee?> RestoreEmployee(int employeeId)
    {
        var existing = await _appDbContext.Employees
            .Include(e => e.Department)
            .FirstOrDefaultAsync(e => e.EmployeeId == employeeId && e.IsDeleted);

        if (existing == null)
        {
            return null;
        }

        existing.IsDeleted = false;
        existing.DeletedAt = null;
        await _appDbContext.SaveChangesAsync();

        return await GetEmployee(employeeId);
    }

    public async Task<Employee?> PurgeEmployee(int employeeId)
    {
        var existing = await _appDbContext.Employees
            .Include(e => e.Department)
            .FirstOrDefaultAsync(e => e.EmployeeId == employeeId && e.IsDeleted);

        if (existing == null)
        {
            return null;
        }

        _appDbContext.Employees.Remove(existing);
        await _appDbContext.SaveChangesAsync();
        return existing;
    }

    public async Task<IReadOnlyCollection<string>> GetReferencedPhotoPaths()
    {
        var paths = await _appDbContext.Employees
            .AsNoTracking()
            .Select(e => new { e.PhotoPath, e.PhotoThumbnailPath })
            .ToListAsync();

        return paths
            .SelectMany(p => new[] { p.PhotoPath, p.PhotoThumbnailPath })
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(path => path!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}

/// <summary>
/// Raised when an update is based on an outdated version of the record.
/// </summary>
public class EmployeeConcurrencyException : Exception
{
    public EmployeeConcurrencyException(int employeeId, int currentVersion, int submittedVersion)
        : base($"Employee {employeeId} was modified concurrently (current version {currentVersion}, submitted version {submittedVersion}).")
    {
        EmployeeId = employeeId;
        CurrentVersion = currentVersion;
        SubmittedVersion = submittedVersion;
    }

    public int EmployeeId { get; }
    public int CurrentVersion { get; }
    public int SubmittedVersion { get; }
}
