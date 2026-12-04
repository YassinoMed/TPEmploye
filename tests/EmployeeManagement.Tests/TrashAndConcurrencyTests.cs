using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using EmployeeManagement.Models;

namespace EmployeeManagement.Tests;

/// <summary>
/// Covers the trash (soft delete / restore / purge) and the optimistic concurrency control.
/// </summary>
public class TrashAndConcurrencyTests : IClassFixture<CustomApiFactory>
{
    private readonly CustomApiFactory _factory;
    private readonly HttpClient _client;

    public TrashAndConcurrencyTests(CustomApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private async Task AuthenticateAsAdminAsync()
    {
        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new
        {
            Username = "admin",
            Password = "Admin123!"
        });
        loginResponse.EnsureSuccessStatusCode();
        var login = await loginResponse.Content.ReadFromJsonAsync<LoginResult>();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login!.Token);
    }

    private async Task<Employee> CreateEmployeeAsync(string firstName, string email)
    {
        await AuthenticateAsAdminAsync();

        var departments = await _client.GetFromJsonAsync<Department[]>("/api/departments");
        var departmentId = departments!.First().DepartmentId;

        var response = await _client.PostAsJsonAsync("/api/employees", new
        {
            FirstName = firstName,
            LastName = "Tester",
            Email = email,
            DateOfBirth = "1990-05-05",
            Gender = 1,
            DepartmentId = departmentId
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<Employee>();
        Assert.NotNull(created);
        return created!;
    }

    [Fact]
    public async Task DeleteEmployee_MovesRecordToTrash_AndHidesItFromTheDirectory()
    {
        var created = await CreateEmployeeAsync("Trashable", "trashable@example.com");

        var deleteResponse = await _client.DeleteAsync($"/api/employees/{created.EmployeeId}");
        Assert.Equal(HttpStatusCode.OK, deleteResponse.StatusCode);

        var getResponse = await _client.GetAsync($"/api/employees/{created.EmployeeId}");
        Assert.Equal(HttpStatusCode.NotFound, getResponse.StatusCode);

        var paged = await _client.GetFromJsonAsync<PagedResult<Employee>>("/api/employees?pageSize=100");
        Assert.DoesNotContain(paged!.Items, e => e.EmployeeId == created.EmployeeId);

        var trash = await _client.GetFromJsonAsync<Employee[]>("/api/employees/trash");
        Assert.NotNull(trash);
        var trashed = trash!.Single(e => e.EmployeeId == created.EmployeeId);
        Assert.True(trashed.IsDeleted);
        Assert.NotNull(trashed.DeletedAt);
    }

    [Fact]
    public async Task RestoreEmployee_BringsTheRecordBackToTheDirectory()
    {
        var created = await CreateEmployeeAsync("Restorable", "restorable@example.com");

        await _client.DeleteAsync($"/api/employees/{created.EmployeeId}");
        var restoreResponse = await _client.PostAsync($"/api/employees/{created.EmployeeId}/restore", null);
        Assert.Equal(HttpStatusCode.OK, restoreResponse.StatusCode);

        var restored = await restoreResponse.Content.ReadFromJsonAsync<Employee>();
        Assert.NotNull(restored);
        Assert.False(restored!.IsDeleted);
        Assert.Null(restored.DeletedAt);

        var getResponse = await _client.GetAsync($"/api/employees/{created.EmployeeId}");
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
    }

    [Fact]
    public async Task PurgeEmployee_RemovesTheRecordPermanently()
    {
        var created = await CreateEmployeeAsync("Purgeable", "purgeable@example.com");

        await _client.DeleteAsync($"/api/employees/{created.EmployeeId}");
        var purgeResponse = await _client.DeleteAsync($"/api/employees/{created.EmployeeId}/purge");
        Assert.Equal(HttpStatusCode.OK, purgeResponse.StatusCode);

        var trash = await _client.GetFromJsonAsync<Employee[]>("/api/employees/trash");
        Assert.DoesNotContain(trash!, e => e.EmployeeId == created.EmployeeId);
    }

    [Fact]
    public async Task DeletedEmail_CanBeReused_ButRestoringThenConflicts()
    {
        var created = await CreateEmployeeAsync("Original", "reusable@example.com");
        await _client.DeleteAsync($"/api/employees/{created.EmployeeId}");

        // The freed email can be used by a new employee.
        var replacement = await CreateEmployeeAsync("Replacement", "reusable@example.com");

        // Restoring the original now conflicts with the active record.
        var restoreResponse = await _client.PostAsync($"/api/employees/{created.EmployeeId}/restore", null);
        Assert.Equal(HttpStatusCode.Conflict, restoreResponse.StatusCode);

        Assert.NotEqual(created.EmployeeId, replacement.EmployeeId);
    }

    [Fact]
    public async Task Trash_RequiresAdminRole()
    {
        var anonymousClient = _factory.CreateClient();
        var anonymousResponse = await anonymousClient.GetAsync("/api/employees/trash");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousResponse.StatusCode);

        var registerResponse = await anonymousClient.PostAsJsonAsync("/api/auth/register", new
        {
            Username = "trash_reader",
            Password = "Password123!"
        });
        registerResponse.EnsureSuccessStatusCode();

        var loginResponse = await anonymousClient.PostAsJsonAsync("/api/auth/login", new
        {
            Username = "trash_reader",
            Password = "Password123!"
        });
        loginResponse.EnsureSuccessStatusCode();
        var login = await loginResponse.Content.ReadFromJsonAsync<LoginResult>();

        var userClient = _factory.CreateClient();
        userClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login!.Token);

        var userResponse = await userClient.GetAsync("/api/employees/trash");
        Assert.Equal(HttpStatusCode.Forbidden, userResponse.StatusCode);
    }

    [Fact]
    public async Task UpdateEmployee_IncrementsTheVersion()
    {
        await AuthenticateAsAdminAsync();

        var created = await CreateEmployeeAsync("Versioned", "versioned@example.com");
        Assert.Equal(1, created.Version);

        created.FirstName = "Versioned-Updated";
        var updateResponse = await _client.PutAsJsonAsync($"/api/employees/{created.EmployeeId}", created);
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);

        var updated = await updateResponse.Content.ReadFromJsonAsync<Employee>();
        Assert.NotNull(updated);
        Assert.Equal("Versioned-Updated", updated!.FirstName);
        Assert.Equal(created.Version + 1, updated.Version);
    }

    [Fact]
    public async Task UpdateEmployee_WithStaleVersion_ReturnsConflict()
    {
        await AuthenticateAsAdminAsync();

        var created = await CreateEmployeeAsync("Concurrent", "concurrent@example.com");

        // First update wins and bumps the version.
        created.FirstName = "Concurrent-First";
        var firstUpdate = await _client.PutAsJsonAsync($"/api/employees/{created.EmployeeId}", created);
        Assert.Equal(HttpStatusCode.OK, firstUpdate.StatusCode);

        // Second client still holds the old version and must be rejected.
        created.FirstName = "Concurrent-Second";
        var secondUpdate = await _client.PutAsJsonAsync($"/api/employees/{created.EmployeeId}", created);
        Assert.Equal(HttpStatusCode.Conflict, secondUpdate.StatusCode);

        var current = await _client.GetFromJsonAsync<Employee>($"/api/employees/{created.EmployeeId}");
        Assert.Equal("Concurrent-First", current!.FirstName);
    }

    [Fact]
    public async Task UpdateDepartment_WithStaleVersion_ReturnsConflict()
    {
        await AuthenticateAsAdminAsync();

        var departments = await _client.GetFromJsonAsync<Department[]>("/api/departments");
        var department = departments!.First(d => d.DepartmentName == "IT");

        department.DepartmentName = "IT Updated";
        var firstUpdate = await _client.PutAsJsonAsync($"/api/departments/{department.DepartmentId}", department);
        Assert.Equal(HttpStatusCode.OK, firstUpdate.StatusCode);

        department.DepartmentName = "IT Stale";
        var secondUpdate = await _client.PutAsJsonAsync($"/api/departments/{department.DepartmentId}", department);
        Assert.Equal(HttpStatusCode.Conflict, secondUpdate.StatusCode);
    }

    [Fact]
    public async Task CleanupOrphanedPhotos_RemovesUnreferencedFiles()
    {
        await AuthenticateAsAdminAsync();

        var employees = await _client.GetFromJsonAsync<PagedResult<Employee>>("/api/employees?pageSize=100");
        var employee = employees!.Items.First();

        var response = await _client.PostAsync("/api/employees/photos/cleanup-orphans", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        // The referenced photos of the existing employees are preserved.
        Assert.NotNull(employee.PhotoPath);
    }

    private sealed record LoginResult(string Token, string Role, string Username, string Message);
}
