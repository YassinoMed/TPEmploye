using EmployeeManagement.Models;

namespace EmployeeManagement.Web.Services;

public interface IEmployeeService
{
    Task<PagedResult<Employee>> GetEmployees(EmployeeQueryParameters parameters);

    /// <summary>
    /// Exports the employees matching the filters using the requested format (csv, xlsx or pdf).
    /// </summary>
    Task<byte[]> ExportEmployeesAsync(
        string? searchTerm,
        int? departmentId,
        string? sortBy = null,
        string? sortDirection = null,
        string format = "csv");
    Task<bool> EmailExists(string email, int? excludingEmployeeId = null);
    Task<Employee?> GetEmployee(int id);
    Task<Employee> CreateEmployee(Employee employee);
    Task<Employee> UpdateEmployee(Employee employee);
    Task<Employee> UploadEmployeePhoto(int employeeId, byte[] fileBytes, string fileName, string contentType);
    Task<Employee> DeleteEmployeePhoto(int employeeId);
    Task DeleteEmployee(int id);
    string ResolvePhotoUrl(string? photoPath);

    /// <summary>
    /// Returns the employees stored in the trash.
    /// </summary>
    Task<List<Employee>> GetDeletedEmployeesAsync();

    /// <summary>
    /// Restores an employee from the trash.
    /// </summary>
    Task<Employee?> RestoreEmployeeAsync(int id);

    /// <summary>
    /// Permanently removes an employee from the trash.
    /// </summary>
    Task PurgeEmployeeAsync(int id);

    /// <summary>
    /// Permanently removes every employee from the trash.
    /// </summary>
    Task EmptyTrashAsync();

    /// <summary>
    /// Removes the uploaded photos that are no longer referenced by an employee.
    /// </summary>
    Task CleanupOrphanedPhotosAsync();

    /// <summary>
    /// Resolves the URL of a thumbnail, falling back to the full-size photo.
    /// </summary>
    string ResolveThumbnailUrl(string? thumbnailPath, string? photoPath);
}
