using EmployeeManagement.Models;

namespace EmployeeManagement.Api.Repositories;

public interface IDepartmentRepository
{
    Task<IEnumerable<Department>> GetDepartments();
    Task<Department?> GetDepartment(int departmentId);
    Task<Department> CreateDepartment(Department department);
    Task<Department?> UpdateDepartment(Department department);
    Task<bool> DeleteDepartment(int departmentId);
    Task<bool> IsDepartmentReferencedByAnyEmployee(int departmentId);
    Task<bool> DepartmentNameExists(string departmentName, int? excludingDepartmentId = null);
}

