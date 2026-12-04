using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using EmployeeManagement.Api.Data;
using EmployeeManagement.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EmployeeManagement.Tests;

/// <summary>
/// Covers the API surface that was previously untested: department writes,
/// reports, audit, CSV export, email uniqueness and the hardened registration flow.
/// </summary>
public class ApiCoverageTests : IClassFixture<CustomApiFactory>
{
    private readonly CustomApiFactory _factory;
    private readonly HttpClient _client;
    private string? _authToken;

    public ApiCoverageTests(CustomApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private async Task AuthenticateAsAdminAsync()
    {
        if (_authToken != null)
        {
            return;
        }

        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new
        {
            Username = "admin",
            Password = "Admin123!"
        });

        loginResponse.EnsureSuccessStatusCode();
        var login = await loginResponse.Content.ReadFromJsonAsync<LoginResult>();
        _authToken = login!.Token;
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _authToken);
    }

    private async Task<(HttpClient Client, string Token)> CreateUserClientAsync(string username)
    {
        var anonymousClient = _factory.CreateClient();
        var registerResponse = await anonymousClient.PostAsJsonAsync("/api/auth/register", new
        {
            Username = username,
            Password = "Password123!"
        });
        registerResponse.EnsureSuccessStatusCode();

        var loginResponse = await anonymousClient.PostAsJsonAsync("/api/auth/login", new
        {
            Username = username,
            Password = "Password123!"
        });
        loginResponse.EnsureSuccessStatusCode();
        var login = await loginResponse.Content.ReadFromJsonAsync<LoginResult>();

        var userClient = _factory.CreateClient();
        userClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login!.Token);
        return (userClient, login.Token);
    }

    [Fact]
    public async Task Department_CrudLifecycle_Works()
    {
        await AuthenticateAsAdminAsync();

        var createResponse = await _client.PostAsJsonAsync("/api/departments", new
        {
            DepartmentName = "Recherche"
        });
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);

        var created = await createResponse.Content.ReadFromJsonAsync<Department>();
        Assert.NotNull(created);
        Assert.Equal("Recherche", created!.DepartmentName);

        var getResponse = await _client.GetAsync($"/api/departments/{created.DepartmentId}");
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);

        created.DepartmentName = "Recherche & Développement";
        var updateResponse = await _client.PutAsJsonAsync($"/api/departments/{created.DepartmentId}", created);
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);

        var updated = await updateResponse.Content.ReadFromJsonAsync<Department>();
        Assert.Equal("Recherche & Développement", updated!.DepartmentName);

        var deleteResponse = await _client.DeleteAsync($"/api/departments/{created.DepartmentId}");
        Assert.Equal(HttpStatusCode.OK, deleteResponse.StatusCode);

        var getDeletedResponse = await _client.GetAsync($"/api/departments/{created.DepartmentId}");
        Assert.Equal(HttpStatusCode.NotFound, getDeletedResponse.StatusCode);
    }

    [Fact]
    public async Task Department_DuplicateName_ReturnsBadRequest()
    {
        await AuthenticateAsAdminAsync();

        var response = await _client.PostAsJsonAsync("/api/departments", new
        {
            DepartmentName = "IT"
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Department_DeleteReferencedByEmployees_ReturnsBadRequest()
    {
        await AuthenticateAsAdminAsync();

        var departments = await _client.GetFromJsonAsync<Department[]>("/api/departments");
        var itDepartment = departments!.First(d => d.DepartmentName == "IT");

        var response = await _client.DeleteAsync($"/api/departments/{itDepartment.DepartmentId}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Reports_DashboardAndBreakdowns_ReturnConsistentAggregates()
    {
        await AuthenticateAsAdminAsync();

        var dashboard = await _client.GetFromJsonAsync<DashboardStats>("/api/reports/dashboard");
        Assert.NotNull(dashboard);
        Assert.True(dashboard!.TotalEmployees >= 4);
        Assert.True(dashboard.TotalDepartments >= 5);
        Assert.Equal(dashboard.TotalEmployees, dashboard.GenderBreakdown.Sum(g => g.Count));

        var departments = await _client.GetFromJsonAsync<DepartmentSummary[]>("/api/reports/departments");
        Assert.NotNull(departments);
        Assert.Equal(dashboard.TotalEmployees, departments!.Sum(d => d.EmployeeCount));

        var genders = await _client.GetFromJsonAsync<GenderSummary[]>("/api/reports/genders");
        Assert.NotNull(genders);
        Assert.Equal(dashboard.TotalEmployees, genders!.Sum(g => g.Count));
    }

    [Fact]
    public async Task Audit_RecordsDepartmentCreationAndDeletion()
    {
        await AuthenticateAsAdminAsync();

        var createResponse = await _client.PostAsJsonAsync("/api/departments", new
        {
            DepartmentName = "Audit Test"
        });
        var created = await createResponse.Content.ReadFromJsonAsync<Department>();
        Assert.NotNull(created);

        var afterCreate = await _client.GetFromJsonAsync<AuditLog[]>(
            $"/api/audit/department/{created!.DepartmentId}");
        Assert.Contains(afterCreate!, log => log.Action == "Created");

        await _client.DeleteAsync($"/api/departments/{created.DepartmentId}");

        var afterDelete = await _client.GetFromJsonAsync<AuditLog[]>(
            $"/api/audit/department/{created.DepartmentId}");
        Assert.Contains(afterDelete!, log => log.Action == "Deleted");
    }

    [Fact]
    public async Task Audit_WithUserRole_ReturnsForbidden()
    {
        var (userClient, _) = await CreateUserClientAsync("audit_user");

        var response = await userClient.GetAsync("/api/audit");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Export_ReturnsCsvWithHeaderAndSeededEmployee()
    {
        await AuthenticateAsAdminAsync();

        var response = await _client.GetAsync("/api/employees/export?departmentId=1");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/csv", response.Content.Headers.ContentType?.MediaType);

        var csv = await response.Content.ReadAsStringAsync();
        Assert.StartsWith("EmployeeId,FirstName,LastName,Email", csv);
        Assert.Contains("Trabelsi", csv);
    }

    [Fact]
    public async Task Export_WithUserRole_ReturnsForbidden()
    {
        var (userClient, _) = await CreateUserClientAsync("export_user");

        var response = await userClient.GetAsync("/api/employees/export");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task EmailExists_DetectsSeededEmailAndHonorsExclusion()
    {
        await AuthenticateAsAdminAsync();

        var existing = await _client.GetFromJsonAsync<bool>(
            "/api/employees/email-exists?email=amine.trabelsi%40company.com");
        Assert.True(existing);

        var excluded = await _client.GetFromJsonAsync<bool>(
            "/api/employees/email-exists?email=amine.trabelsi%40company.com&excludingEmployeeId=1");
        Assert.False(excluded);

        var unknown = await _client.GetFromJsonAsync<bool>(
            "/api/employees/email-exists?email=nobody%40company.com");
        Assert.False(unknown);
    }

    [Fact]
    public async Task AnonymousRegistration_WithAdminRole_IsForcedToUser()
    {
        var anonymousClient = _factory.CreateClient();

        var response = await anonymousClient.PostAsJsonAsync("/api/auth/register", new
        {
            Username = "escalation_attempt",
            Password = "Password123!",
            Role = "Admin"
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var registered = await response.Content.ReadFromJsonAsync<RegisterResult>();
        Assert.NotNull(registered);
        Assert.Equal("User", registered!.Role);
    }

    [Fact]
    public async Task Registration_WithWeakPassword_ReturnsBadRequest()
    {
        var anonymousClient = _factory.CreateClient();

        var response = await anonymousClient.PostAsJsonAsync("/api/auth/register", new
        {
            Username = "weak_password",
            Password = "abc"
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Registration_StoresPasswordAsPbkdf2()
    {
        var anonymousClient = _factory.CreateClient();
        var response = await anonymousClient.PostAsJsonAsync("/api/auth/register", new
        {
            Username = "pbkdf2_user",
            Password = "Password123!"
        });
        response.EnsureSuccessStatusCode();

        using var scope = _factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = await dbContext.Users.SingleAsync(u => u.Username == "pbkdf2_user");

        Assert.StartsWith("PBKDF2$SHA256$", user.PasswordHash);
    }

    private sealed record LoginResult(string Token, string Role, string Username, string Message);

    private sealed record RegisterResult(int Id, string Username, string Role, string Message);
}
