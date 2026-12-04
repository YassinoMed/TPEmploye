using EmployeeManagement.Api.Data;
using EmployeeManagement.Models;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagement.Api.Repositories;

public class DepartmentRepository : IDepartmentRepository
{
    private readonly AppDbContext _appDbContext;

    public DepartmentRepository(AppDbContext appDbContext)
    {
        _appDbContext = appDbContext;
    }

    public async Task<IEnumerable<Department>> GetDepartments()
    {
        return await _appDbContext.Departments
            .AsNoTracking()
            .OrderBy(d => d.DepartmentId)
            .Select(d => new Department
            {
                DepartmentId = d.DepartmentId,
                DepartmentName = d.DepartmentName,
                CreatedAt = d.CreatedAt,
                UpdatedAt = d.UpdatedAt,
                CreatedBy = d.CreatedBy,
                UpdatedBy = d.UpdatedBy,
                Version = d.Version,
                EmployeeCount = _appDbContext.Employees.Count(e => e.DepartmentId == d.DepartmentId && !e.IsDeleted)
            })
            .ToListAsync();
    }

    public async Task<Department?> GetDepartment(int departmentId)
    {
        return await _appDbContext.Departments
            .AsNoTracking()
            .Where(d => d.DepartmentId == departmentId)
            .Select(d => new Department
            {
                DepartmentId = d.DepartmentId,
                DepartmentName = d.DepartmentName,
                CreatedAt = d.CreatedAt,
                UpdatedAt = d.UpdatedAt,
                CreatedBy = d.CreatedBy,
                UpdatedBy = d.UpdatedBy,
                Version = d.Version,
                EmployeeCount = _appDbContext.Employees.Count(e => e.DepartmentId == d.DepartmentId && !e.IsDeleted)
            })
            .FirstOrDefaultAsync();
    }

    public async Task<Department> CreateDepartment(Department department)
    {
        var result = await _appDbContext.Departments.AddAsync(department);
        await _appDbContext.SaveChangesAsync();
        return result.Entity;
    }

    public async Task<Department?> UpdateDepartment(Department department)
    {
        var existing = await _appDbContext.Departments
            .FirstOrDefaultAsync(d => d.DepartmentId == department.DepartmentId);

        if (existing == null)
        {
            return null;
        }

        // Optimistic concurrency: reject updates based on an outdated version.
        if (department.Version > 0 && department.Version != existing.Version)
        {
            throw new DepartmentConcurrencyException(
                department.DepartmentId,
                existing.Version,
                department.Version);
        }

        existing.DepartmentName = department.DepartmentName;

        await _appDbContext.SaveChangesAsync();

        return await GetDepartment(existing.DepartmentId);
    }

    public async Task<bool> DeleteDepartment(int departmentId)
    {
        var existing = await _appDbContext.Departments
            .FirstOrDefaultAsync(d => d.DepartmentId == departmentId);

        if (existing == null)
        {
            return false;
        }

        _appDbContext.Departments.Remove(existing);
        await _appDbContext.SaveChangesAsync();
        return true;
    }

    public async Task<bool> IsDepartmentReferencedByAnyEmployee(int departmentId)
    {
        return await _appDbContext.Employees
            .AsNoTracking()
            .AnyAsync(e => e.DepartmentId == departmentId && !e.IsDeleted);
    }

    public async Task<bool> DepartmentNameExists(string departmentName, int? excludingDepartmentId = null)
    {
        if (string.IsNullOrWhiteSpace(departmentName))
        {
            return false;
        }

        var query = _appDbContext.Departments
            .AsNoTracking()
            .Where(d => d.DepartmentName.ToLower() == departmentName.Trim().ToLower());

        if (excludingDepartmentId.HasValue)
        {
            query = query.Where(d => d.DepartmentId != excludingDepartmentId.Value);
        }

        return await query.AnyAsync();
    }
}

/// <summary>
/// Raised when an update is based on an outdated version of the department.
/// </summary>
public class DepartmentConcurrencyException : Exception
{
    public DepartmentConcurrencyException(int departmentId, int currentVersion, int submittedVersion)
        : base($"Department {departmentId} was modified concurrently (current version {currentVersion}, submitted version {submittedVersion}).")
    {
        DepartmentId = departmentId;
        CurrentVersion = currentVersion;
        SubmittedVersion = submittedVersion;
    }

    public int DepartmentId { get; }
    public int CurrentVersion { get; }
    public int SubmittedVersion { get; }
}

