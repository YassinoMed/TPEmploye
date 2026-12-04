using EmployeeManagement.Models;

namespace EmployeeManagement.Web.Services;

public interface IDepartmentService
{
    Task<IEnumerable<Department>> GetDepartments();
    Task<Department?> GetDepartment(int id);
    Task<Department> CreateDepartment(Department department);
    Task<Department> UpdateDepartment(Department department);
    Task DeleteDepartment(int id);

    /// <summary>
    /// Exports the departments using the requested format (csv, xlsx or pdf).
    /// </summary>
    Task<byte[]> ExportDepartmentsAsync(string format = "csv");
}

