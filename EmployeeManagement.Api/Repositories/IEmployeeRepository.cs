using EmployeeManagement.Models;

namespace EmployeeManagement.Api.Repositories;

public interface IEmployeeRepository
{
    Task<PagedResult<Employee>> GetEmployees(EmployeeQueryParameters parameters);
    Task<IEnumerable<Employee>> GetEmployeesForExport(EmployeeQueryParameters parameters);
    Task<Employee?> GetEmployee(int employeeId);
    Task<Employee> AddEmployee(Employee employee);
    Task<Employee?> UpdateEmployee(Employee employee);
    Task<bool> EmailExists(string email, int? excludingEmployeeId = null);
    Task<Employee?> UpdateEmployeePhoto(int employeeId, string photoPath, string? thumbnailPath = null);
    Task<bool> IsPhotoReferencedByAnyEmployee(string photoPath, int? excludingEmployeeId = null);

    /// <summary>
    /// Moves an employee to the trash (soft delete).
    /// </summary>
    Task<Employee?> DeleteEmployee(int employeeId);

    /// <summary>
    /// Returns the employees currently stored in the trash.
    /// </summary>
    Task<IReadOnlyList<Employee>> GetDeletedEmployees();

    /// <summary>
    /// Restores an employee from the trash.
    /// </summary>
    Task<Employee?> RestoreEmployee(int employeeId);

    /// <summary>
    /// Permanently removes an employee from the trash.
    /// </summary>
    Task<Employee?> PurgeEmployee(int employeeId);

    /// <summary>
    /// Returns every managed photo path referenced by an employee (active or deleted).
    /// </summary>
    Task<IReadOnlyCollection<string>> GetReferencedPhotoPaths();
}
