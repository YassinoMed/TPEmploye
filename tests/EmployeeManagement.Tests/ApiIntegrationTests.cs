using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using EmployeeManagement.Api.Data;
using EmployeeManagement.Models;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace EmployeeManagement.Tests;

public class CustomApiFactory : WebApplicationFactory<Program>, IDisposable
{
    private readonly string _dbPath = Path.Combine(
        Path.GetTempPath(),
        $"emp_mgmt_api_test_{Guid.NewGuid():N}.db");

    /// <summary>
    /// File outbox used by the email sender in tests: no SMTP server is needed,
    /// and each factory gets its own directory so tests never read each other's mail.
    /// </summary>
    public string OutboxDirectory { get; } = Path.Combine(
        Path.GetTempPath(),
        $"emp_mgmt_outbox_{Guid.NewGuid():N}");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Email:OutboxDirectory"] = OutboxDirectory,
                ["Email:PublicWebUrl"] = "http://localhost:5281"
            });
        });

        builder.ConfigureServices(services =>
        {
            var descriptor = services.SingleOrDefault(
                d => d.ServiceType == typeof(DbContextOptions<AppDbContext>));
            if (descriptor != null)
            {
                services.Remove(descriptor);
            }

            services.AddDbContext<AppDbContext>(options =>
                options.UseSqlite($"Data Source={_dbPath}"));
        });
    }

    /// <summary>
    /// Returns the most recent transactional email sent to the given address, or
    /// <c>null</c> when the outbox does not contain one.
    /// </summary>
    public string? FindLatestEmailTo(string recipient)
    {
        if (!Directory.Exists(OutboxDirectory))
        {
            return null;
        }

        foreach (var path in Directory.GetFiles(OutboxDirectory, "*.txt")
                     .OrderByDescending(File.GetLastWriteTimeUtc))
        {
            var content = File.ReadAllText(path);
            if (content.Contains($"To: {recipient}", StringComparison.OrdinalIgnoreCase))
            {
                return content;
            }
        }

        return null;
    }

    /// <summary>
    /// Extracts the raw token from the first <c>token=</c> link contained in a
    /// message written to the file outbox.
    /// </summary>
    public static string? ExtractToken(string? emailContent)
    {
        if (string.IsNullOrWhiteSpace(emailContent))
        {
            return null;
        }

        var marker = emailContent.IndexOf("token=", StringComparison.OrdinalIgnoreCase);
        if (marker < 0)
        {
            return null;
        }

        var start = marker + "token=".Length;
        var end = start;
        while (end < emailContent.Length
               && !char.IsWhiteSpace(emailContent[end])
               && emailContent[end] != '&')
        {
            end++;
        }

        var raw = emailContent[start..end].Trim();
        return raw.Length == 0 ? null : Uri.UnescapeDataString(raw);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (File.Exists(_dbPath))
        {
            try
            {
                File.Delete(_dbPath);
            }
            catch
            {
                // Ignore temp cleanup race if SQLite handle is still closing.
            }
        }

        if (Directory.Exists(OutboxDirectory))
        {
            try
            {
                Directory.Delete(OutboxDirectory, recursive: true);
            }
            catch
            {
                // Ignore temp cleanup race with the email writer.
            }
        }
    }
}

public class ApiIntegrationTests : IClassFixture<CustomApiFactory>
{
    private readonly HttpClient _client;
    private string? _authToken;

    public ApiIntegrationTests(CustomApiFactory factory)
    {
        _client = factory.CreateClient();
    }

    private record LoginResult(string Token, string Role, string Username, string Message);

    private async Task EnsureAuthenticatedAsync()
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

        var loginResult = await loginResponse.Content.ReadFromJsonAsync<LoginResult>();
        _authToken = loginResult!.Token;

        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", _authToken);
    }

    [Fact]
    public async Task GetDepartments_ReturnsFiveSeededDepartments()
    {
        await EnsureAuthenticatedAsync();

        var response = await _client.GetAsync("/api/departments");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var departments = await response.Content.ReadFromJsonAsync<Department[]>();
        Assert.NotNull(departments);
        Assert.Equal(5, departments!.Length);
    }

    [Fact]
    public async Task GetDepartment_InvalidId_ReturnsNotFound()
    {
        await EnsureAuthenticatedAsync();

        var response = await _client.GetAsync("/api/departments/99999");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetEmployees_ReturnsSeededEmployeesWithDepartment()
    {
        await EnsureAuthenticatedAsync();

        var response = await _client.GetAsync("/api/employees");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var paged = await response.Content.ReadFromJsonAsync<PagedResult<Employee>>();
        var employees = paged!.Items;
        Assert.NotNull(employees);
        Assert.True(employees.Count >= 4);
        Assert.All(employees, e => Assert.NotNull(e.Department));
    }

    [Fact]
    public async Task GetEmployee_NonExistentId_ReturnsNotFound()
    {
        await EnsureAuthenticatedAsync();

        var response = await _client.GetAsync("/api/employees/99999");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task CreateUpdateAndDeleteEmployee_FullLifecycleWorks()
    {
        await EnsureAuthenticatedAsync();

        var departments = await _client.GetFromJsonAsync<Department[]>("/api/departments");
        Assert.NotNull(departments);
        var itDept = departments!.First(d => d.DepartmentName == "IT");
        var financeDept = departments!.First(d => d.DepartmentName == "Finance");

        var newEmployee = new Employee
        {
            FirstName = "Karim",
            LastName = "Ziani",
            Email = "karim.ziani@company.com",
            DateOfBirth = new DateTime(1991, 8, 12),
            Gender = Gender.Male,
            DepartmentId = itDept.DepartmentId,
            PhotoPath = "images/john.svg"
        };

        // POST
        var createResponse = await _client.PostAsJsonAsync("/api/employees", newEmployee);
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var created = await createResponse.Content.ReadFromJsonAsync<Employee>();
        Assert.NotNull(created);
        Assert.Equal("IT", created!.Department?.DepartmentName);

        // PUT (change department to Finance)
        created.LastName = "Ziani-Modified";
        created.DepartmentId = financeDept.DepartmentId;
        created.Department = null;

        var updateResponse = await _client.PutAsJsonAsync($"/api/employees/{created.EmployeeId}", created);
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);
        var updated = await updateResponse.Content.ReadFromJsonAsync<Employee>();
        Assert.NotNull(updated);
        Assert.Equal("Ziani-Modified", updated!.LastName);
        Assert.Equal("Finance", updated.Department?.DepartmentName);

        // DELETE
        var deleteResponse = await _client.DeleteAsync($"/api/employees/{created.EmployeeId}");
        Assert.Equal(HttpStatusCode.OK, deleteResponse.StatusCode);

        var getDeletedResponse = await _client.GetAsync($"/api/employees/{created.EmployeeId}");
        Assert.Equal(HttpStatusCode.NotFound, getDeletedResponse.StatusCode);
    }

    [Fact]
    public async Task CreateEmployee_WithInvalidPayloadOrUnknownDepartment_ReturnsBadRequest()
    {
        await EnsureAuthenticatedAsync();

        var invalidEmployee = new Employee
        {
            FirstName = "",
            LastName = "X",
            Email = "invalid",
            DateOfBirth = new DateTime(1990, 1, 1),
            DepartmentId = 99999
        };

        var response = await _client.PostAsJsonAsync("/api/employees", invalidEmployee);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task UpdateEmployee_IdMismatch_ReturnsBadRequest()
    {
        await EnsureAuthenticatedAsync();

        var employee = new Employee
        {
            EmployeeId = 2,
            FirstName = "Test",
            LastName = "User",
            Email = "test@company.com",
            DateOfBirth = new DateTime(1990, 1, 1),
            DepartmentId = 1
        };

        var response = await _client.PutAsJsonAsync("/api/employees/1", employee);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task ApiResponse_EchoesConfiguredCorsOrigin()
    {
        await EnsureAuthenticatedAsync();

        var request = new HttpRequestMessage(HttpMethod.Get, "/api/departments");
        request.Headers.Add("Origin", "http://localhost:5281");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.TryGetValues("Access-Control-Allow-Origin", out var values));
        Assert.Contains("http://localhost:5281", values);
    }

    [Fact]
    public async Task UnauthenticatedRequest_ReturnsUnauthorized()
    {
        // No authentication token set - use a fresh client without auth header.
        var unauthClient = _client;
        unauthClient.DefaultRequestHeaders.Authorization = null;

        var response = await unauthClient.GetAsync("/api/employees");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_WithValidCredentials_ReturnsToken()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/login", new
        {
            Username = "admin",
            Password = "Admin123!"
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<LoginResult>();
        Assert.NotNull(result);
        Assert.NotNull(result.Token);
    }

    [Fact]
    public async Task Login_WithInvalidCredentials_ReturnsUnauthorized()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/login", new
        {
            Username = "admin",
            Password = "WrongPassword"
        });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Register_DuplicateUsername_ReturnsBadRequest()
    {
        await EnsureAuthenticatedAsync();

        var response = await _client.PostAsJsonAsync("/api/auth/register", new
        {
            Username = "admin",
            Password = "Password123!"
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Register_NewUser_ReturnsCreated()
    {
        await EnsureAuthenticatedAsync();

        var response = await _client.PostAsJsonAsync("/api/auth/register", new
        {
            Username = "testuser",
            Password = "Password123!"
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
