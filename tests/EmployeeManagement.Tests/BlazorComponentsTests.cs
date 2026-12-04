using Bunit;
using EmployeeManagement.Models;
using EmployeeManagement.Web.Pages;
using EmployeeManagement.Web.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace EmployeeManagement.Tests;

internal sealed class FakeEmployeeService : IEmployeeService
{
    public List<Employee> Store { get; } = new()
    {
        new Employee
        {
            EmployeeId = 1,
            FirstName = "John",
            LastName = "Hastings",
            Email = "john.hastings@company.com",
            DateOfBirth = new DateTime(1985, 10, 5),
            Gender = Gender.Male,
            DepartmentId = 1,
            Department = new Department { DepartmentId = 1, DepartmentName = "IT" },
            PhotoPath = "images/john.svg"
        },
        new Employee
        {
            EmployeeId = 2,
            FirstName = "Sara",
            LastName = "Longway",
            Email = "sara.longway@company.com",
            DateOfBirth = new DateTime(1994, 3, 18),
            Gender = Gender.Female,
            DepartmentId = 2,
            Department = new Department { DepartmentId = 2, DepartmentName = "HR" },
            PhotoPath = "/uploads/employees/sara-custom.png"
        }
    };

    public List<Employee> Trash { get; } = new()
    {
        new Employee
        {
            EmployeeId = 99,
            FirstName = "Deleted",
            LastName = "Person",
            Email = "deleted.person@company.com",
            DateOfBirth = new DateTime(1988, 1, 1),
            Gender = Gender.Male,
            DepartmentId = 1,
            Department = new Department { DepartmentId = 1, DepartmentName = "IT" },
            PhotoPath = "/uploads/employees/deleted.png",
            PhotoThumbnailPath = "/uploads/employees/deleted_thumb.png",
            IsDeleted = true,
            DeletedAt = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc)
        }
    };

    public int? LastDeletedId { get; private set; }
    public int? LastPhotoDeletedId { get; private set; }
    public Employee? LastUpdatedEmployee { get; private set; }
    public int? LastRestoredId { get; private set; }
    public int? LastPurgedId { get; private set; }
    public bool TrashEmptied { get; private set; }

    public Task<bool> EmailExists(string email, int? excludingEmployeeId = null)
    {
        var exists = Store.Any(e =>
            e.Email.Equals(email, StringComparison.OrdinalIgnoreCase)
            && (!excludingEmployeeId.HasValue || e.EmployeeId != excludingEmployeeId.Value));
        return Task.FromResult(exists);
    }

    public Task<byte[]> ExportEmployeesAsync(
        string? searchTerm,
        int? departmentId,
        string? sortBy = null,
        string? sortDirection = null,
        string format = "csv")
    {
        var csv = "EmployeeId,FirstName,LastName,Email,DateOfBirth,Gender,DepartmentId,DepartmentName,PhotoPath\n";
        csv += "1,John,Hastings,john@company.com,1985-10-05,Male,1,IT,images/john.svg\n";
        return Task.FromResult(System.Text.Encoding.UTF8.GetBytes(csv));
    }

    public Task<PagedResult<Employee>> GetEmployees(EmployeeQueryParameters parameters)
    {
        var query = Store.AsQueryable();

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

        var totalCount = query.Count();
        var items = query
            .OrderBy(e => e.EmployeeId)
            .Skip((parameters.PageNumber - 1) * parameters.PageSize)
            .Take(parameters.PageSize)
            .ToList();

        return Task.FromResult(new PagedResult<Employee>
        {
            Items = items,
            TotalCount = totalCount,
            PageNumber = parameters.PageNumber,
            PageSize = parameters.PageSize
        });
    }

    public Task<Employee?> GetEmployee(int id) =>
        Task.FromResult(Store.FirstOrDefault(e => e.EmployeeId == id));

    public Task<Employee> CreateEmployee(Employee employee)
    {
        employee.EmployeeId = Store.Count == 0 ? 1 : Store.Max(e => e.EmployeeId) + 1;
        Store.Add(employee);
        return Task.FromResult(employee);
    }

    public Task<Employee> UpdateEmployee(Employee employee)
    {
        LastUpdatedEmployee = employee;
        var index = Store.FindIndex(e => e.EmployeeId == employee.EmployeeId);
        if (index >= 0)
        {
            Store[index] = employee;
        }
        return Task.FromResult(employee);
    }

    public Task<Employee> UploadEmployeePhoto(int employeeId, byte[] fileBytes, string fileName, string contentType)
    {
        var emp = Store.First(e => e.EmployeeId == employeeId);
        emp.PhotoPath = $"/uploads/employees/uploaded_{employeeId}.png";
        return Task.FromResult(emp);
    }

    public Task<Employee> DeleteEmployeePhoto(int employeeId)
    {
        LastPhotoDeletedId = employeeId;
        var emp = Store.First(e => e.EmployeeId == employeeId);
        emp.PhotoPath = "images/avatar-default.svg";
        return Task.FromResult(emp);
    }

    public Task DeleteEmployee(int id)
    {
        LastDeletedId = id;
        Store.RemoveAll(e => e.EmployeeId == id);
        return Task.CompletedTask;
    }

    public Task<List<Employee>> GetDeletedEmployeesAsync() =>
        Task.FromResult(Trash.ToList());

    public Task<Employee?> RestoreEmployeeAsync(int id)
    {
        LastRestoredId = id;
        var employee = Trash.FirstOrDefault(e => e.EmployeeId == id);
        if (employee == null)
        {
            return Task.FromResult<Employee?>(null);
        }

        employee.IsDeleted = false;
        employee.DeletedAt = null;
        Trash.Remove(employee);
        return Task.FromResult<Employee?>(employee);
    }

    public Task PurgeEmployeeAsync(int id)
    {
        LastPurgedId = id;
        Trash.RemoveAll(e => e.EmployeeId == id);
        return Task.CompletedTask;
    }

    public Task EmptyTrashAsync()
    {
        TrashEmptied = true;
        Trash.Clear();
        return Task.CompletedTask;
    }

    public Task CleanupOrphanedPhotosAsync() => Task.CompletedTask;

    public string ResolveThumbnailUrl(string? thumbnailPath, string? photoPath) =>
        ResolvePhotoUrl(string.IsNullOrWhiteSpace(thumbnailPath) ? photoPath : thumbnailPath);

    public string ResolvePhotoUrl(string? photoPath)
    {
        if (string.IsNullOrWhiteSpace(photoPath))
        {
            return "images/avatar-default.svg";
        }

        if (photoPath.StartsWith("/uploads/", StringComparison.OrdinalIgnoreCase))
        {
            return $"http://localhost:5280{photoPath}";
        }

        return photoPath.TrimStart('/');
    }
}

internal sealed class FakeDepartmentService : IDepartmentService
{
    public List<Department> Departments { get; } = new()
    {
        new Department { DepartmentId = 1, DepartmentName = "IT" },
        new Department { DepartmentId = 2, DepartmentName = "HR" },
        new Department { DepartmentId = 3, DepartmentName = "Finance" }
    };

    public Task<IEnumerable<Department>> GetDepartments() =>
        Task.FromResult<IEnumerable<Department>>(Departments);

    public Task<Department?> GetDepartment(int id) =>
        Task.FromResult(Departments.FirstOrDefault(d => d.DepartmentId == id));

    public Task<Department> CreateDepartment(Department department)
    {
        department.DepartmentId = Departments.Count == 0 ? 1 : Departments.Max(d => d.DepartmentId) + 1;
        Departments.Add(department);
        return Task.FromResult(department);
    }

    public Task<Department> UpdateDepartment(Department department)
    {
        var index = Departments.FindIndex(d => d.DepartmentId == department.DepartmentId);
        if (index >= 0)
        {
            Departments[index] = department;
        }
        return Task.FromResult(department);
    }

    public Task DeleteDepartment(int id)
    {
        Departments.RemoveAll(d => d.DepartmentId == id);
        return Task.CompletedTask;
    }

    public Task<byte[]> ExportDepartmentsAsync(string format = "csv")
    {
        var csv = "DepartmentId,DepartmentName,EmployeeCount,CreatedAt\n";
        return Task.FromResult(System.Text.Encoding.UTF8.GetBytes(csv));
    }
}

public class BlazorComponentsTests : TestContext
{
    public BlazorComponentsTests()
    {
        Services.AddSingleton<ILocalizationService>(new FakeLocalizationService());
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public void EmployeeList_RendersCircularPhotosAndDeletesAfterConfirmation()
    {
        var employeeService = new FakeEmployeeService();
        var departmentService = new FakeDepartmentService();
        Services.AddSingleton<IEmployeeService>(employeeService);
        Services.AddSingleton<IDepartmentService>(departmentService);

        var cut = RenderComponent<EmployeeList>();

        Assert.Contains("John Hastings", cut.Markup);
        Assert.Contains("Sara Longway", cut.Markup);
        Assert.Contains("employee-avatar-circle", cut.Markup);
        Assert.Contains("http://localhost:5280/uploads/employees/sara-custom.png", cut.Markup);

        // Click Delete on first employee -> opens modal
        cut.FindAll("button.btn-danger")[0].Click();
        Assert.Contains("Confirm Deletion", cut.Markup);

        // Confirm delete
        cut.Find("[role='dialog'] button.btn-danger").Click();

        Assert.Equal(1, employeeService.LastDeletedId);
        Assert.Contains("Employee John Hastings was moved to the trash.", cut.Markup);
        Assert.Single(cut.FindAll(".employee-card"));
        Assert.DoesNotContain("john.hastings@company.com", cut.Markup);
        Assert.Contains("Sara Longway", cut.Markup);
    }

    [Fact]
    public void EmployeeTrash_ListsDeletedEmployeesAndRestoresOnDemand()
    {
        var employeeService = new FakeEmployeeService();
        Services.AddSingleton<IEmployeeService>(employeeService);

        var cut = RenderComponent<EmployeeTrash>();

        Assert.Contains("Deleted Person", cut.Markup);
        Assert.Contains("deleted.person@company.com", cut.Markup);
        Assert.Contains("http://localhost:5280/uploads/employees/deleted_thumb.png", cut.Markup);

        // Restore the record.
        cut.Find("button.btn-outline-success").Click();
        Assert.Equal(99, employeeService.LastRestoredId);
        Assert.Contains("Employee Deleted Person was restored.", cut.Markup);
    }

    [Fact]
    public void EmployeeTrash_PurgesPermanentlyAfterConfirmation()
    {
        var employeeService = new FakeEmployeeService();
        Services.AddSingleton<IEmployeeService>(employeeService);

        var cut = RenderComponent<EmployeeTrash>();

        // Purging requires an explicit confirmation.
        cut.Find("button.btn-outline-danger").Click();
        Assert.Contains("Confirm permanent deletion", cut.Markup);
        cut.Find("[role='dialog'] button.btn-danger").Click();
        Assert.Equal(99, employeeService.LastPurgedId);
        Assert.Contains("Employee Deleted Person was permanently deleted.", cut.Markup);
    }

    [Fact]
    public void EmployeeTrash_EmptyTrashClearsTheDeletedRecords()
    {
        var employeeService = new FakeEmployeeService();
        Services.AddSingleton<IEmployeeService>(employeeService);

        var cut = RenderComponent<EmployeeTrash>();
        cut.Find("button.btn-danger").Click();

        Assert.True(employeeService.TrashEmptied);
        Assert.Contains("The trash was emptied.", cut.Markup);
    }

    [Fact]
    public void EmployeeDetails_DisplaysDepartmentAndResolvedPhotoAndHandlesInvalidIds()
    {
        Services.AddSingleton<IEmployeeService>(new FakeEmployeeService());

        var validCut = RenderComponent<EmployeeDetails>(p => p.Add(x => x.Id, "2"));
        Assert.Contains("Sara Longway", validCut.Markup);
        Assert.Contains("HR", validCut.Markup);
        Assert.Contains("http://localhost:5280/uploads/employees/sara-custom.png", validCut.Markup);

        var invalidCut = RenderComponent<EmployeeDetails>(p => p.Add(x => x.Id, "abc"));
        Assert.Contains("Invalid employee ID", invalidCut.Markup);

        var missingCut = RenderComponent<EmployeeDetails>(p => p.Add(x => x.Id, "999"));
        Assert.Contains("was not found", missingCut.Markup);

        var defaultCut = RenderComponent<EmployeeDetails>();
        Assert.Contains("John Hastings", defaultCut.Markup);
    }

    [Fact]
    public void EditEmployee_BindsDepartmentsAndPersistsDepartmentChange()
    {
        var employeeService = new FakeEmployeeService();
        var departmentService = new FakeDepartmentService();
        Services.AddSingleton<IEmployeeService>(employeeService);
        Services.AddSingleton<IDepartmentService>(departmentService);

        var cut = RenderComponent<EditEmployee>(p => p.Add(x => x.Id, "1"));

        var select = cut.Find("#department");
        Assert.Contains("IT", select.InnerHtml);
        Assert.Contains("HR", select.InnerHtml);
        Assert.Contains("Finance", select.InnerHtml);
        Assert.Equal("1", select.GetAttribute("value"));

        select.Change("3");
        cut.Find("form").Submit();

        Assert.NotNull(employeeService.LastUpdatedEmployee);
        Assert.Equal(3, employeeService.LastUpdatedEmployee!.DepartmentId);

        var nav = Services.GetRequiredService<NavigationManager>();
        Assert.EndsWith("/EmployeeList?saved=updated", nav.Uri);
    }

    [Fact]
    public void EditEmployee_RemovePhotoAndSave_InvokesDeletePhotoEndpoint()
    {
        var employeeService = new FakeEmployeeService();
        var departmentService = new FakeDepartmentService();
        Services.AddSingleton<IEmployeeService>(employeeService);
        Services.AddSingleton<IDepartmentService>(departmentService);

        var cut = RenderComponent<EditEmployee>(p => p.Add(x => x.Id, "2"));

        Assert.Contains("http://localhost:5280/uploads/employees/sara-custom.png", cut.Markup);

        cut.Find("button.btn-outline-danger").Click();
        Assert.Contains("Default avatar selected", cut.Markup);

        cut.Find("form").Submit();

        Assert.Equal(2, employeeService.LastPhotoDeletedId);
        Assert.Equal("images/avatar-default.svg", employeeService.Store.First(e => e.EmployeeId == 2).PhotoPath);
    }

    [Fact]
    public void EditEmployee_CreateModeValidation_BlocksInvalidDepartmentAndEmptyFields()
    {
        var employeeService = new FakeEmployeeService();
        var departmentService = new FakeDepartmentService();
        Services.AddSingleton<IEmployeeService>(employeeService);
        Services.AddSingleton<IDepartmentService>(departmentService);

        var cut = RenderComponent<EditEmployee>();

        cut.Find("form").Submit();

        Assert.Contains("First name is required.", cut.Markup);
        Assert.Contains("Please select a department.", cut.Markup);
        Assert.Equal(2, employeeService.Store.Count);
    }

    private sealed class FakeLocalizationService : ILocalizationService
    {
        public Task<string> GetString(string key, params object[] args) =>
            Task.FromResult(args.Length == 0 ? key : string.Format(key, args));

        public Task<IReadOnlyDictionary<string, string>> GetStrings(params string[] keys) =>
            Task.FromResult<IReadOnlyDictionary<string, string>>(
                keys.ToDictionary(key => key, key => key, StringComparer.OrdinalIgnoreCase));

        public Task<string> GetCurrentCultureAsync() => Task.FromResult("en");
        public Task SetCultureAsync(string culture) => Task.CompletedTask;
        public Task<IEnumerable<string>> GetSupportedCulturesAsync() => Task.FromResult<IEnumerable<string>>(new[] { "en", "fr" });
    }
}
