using Bunit;
using EmployeeManagement.Models;
using EmployeeManagement.Web.Pages;
using EmployeeManagement.Web.Services;
using EmployeeManagement.Web.Models;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System.Collections.Generic;

namespace EmployeeManagement.Tests;

/// <summary>
/// Additional bUnit tests for pages that were not covered by the original
/// <see cref="BlazorComponentsTests"/> suite (see backlog item #25).
/// Each test verifies that the page renders without error and displays its
/// main content, using fake services instead of real HTTP calls.
/// </summary>
public class BlazorAdditionalComponentsTests : TestContext
{
    public BlazorAdditionalComponentsTests()
    {
        Services.AddSingleton<ILocalizationService>(new FakeLocalizationService());
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    // ------------------------------------------------------------------
    // Localization fake
    // ------------------------------------------------------------------

    private sealed class FakeLocalizationService : ILocalizationService
    {
        public Task<string> GetString(string key, params object[] args) =>
            Task.FromResult(key);
        public Task<IReadOnlyDictionary<string, string>> GetStrings(params string[] keys) =>
            Task.FromResult<IReadOnlyDictionary<string, string>>(keys.ToDictionary(k => k, k => k));
        public Task<string> GetCurrentCultureAsync() => Task.FromResult("en");
        public Task SetCultureAsync(string culture) => Task.CompletedTask;
        public Task<IEnumerable<string>> GetSupportedCulturesAsync() =>
            Task.FromResult<IEnumerable<string>>(new[] { "en", "fr" });
    }

    // ------------------------------------------------------------------
    // Fakes
    // ------------------------------------------------------------------

    private sealed class FakeAuthService : IAuthService
    {
        public bool IsAuthenticatedResult = true;
        public string? Username = "test-user";
        public string? Role = "User";
        public LoginResult LoginResult = new()
        {
            Success = true,
            Response = new LoginResponse
            {
                Token = "fake-token",
                Role = "User",
                Username = "test-user",
                Message = "Login successful."
            }
        };
        public RegistrationResult RegisterResult = new()
        {
            Success = true,
            Message = "Account created."
        };
        public bool ChangePasswordCalled;
        public string? LastCurrentPassword;
        public string? LastNewPassword;

        public Task<bool> IsAuthenticated() => Task.FromResult(IsAuthenticatedResult);
        public Task<string?> GetTokenAsync() => Task.FromResult<string?>("fake-token");
        public Task<string?> GetValidTokenAsync() => Task.FromResult<string?>("fake-token");
        public Task<LoginResult> LoginAsync(string username, string password) =>
            Task.FromResult(LoginResult);
        public Task<bool> TryRefreshTokenAsync(string? staleAccessToken = null) =>
            Task.FromResult(true);
        public Task LogoutAsync() => Task.CompletedTask;
        public Task<string?> GetUsernameAsync() => Task.FromResult<string?>(Username);
        public Task<string?> GetRoleAsync() => Task.FromResult<string?>(Role);
        public Task<RegistrationResult> RegisterAsync(string username, string email, string password) =>
            Task.FromResult(RegisterResult);
        public Task<(bool Success, string? Error)> VerifyEmailAsync(string token) =>
            Task.FromResult<ValueTuple<bool, string?>>((true, null));
        public Task<(bool Success, string? Error)> ResendVerificationAsync(string email) =>
            Task.FromResult<ValueTuple<bool, string?>>((true, null));
        public Task<(bool Success, string? Error)> ForgotPasswordAsync(string email) =>
            Task.FromResult<ValueTuple<bool, string?>>((true, null));
        public Task<(bool Success, string? Error)> ResetPasswordAsync(string token, string newPassword) =>
            Task.FromResult<ValueTuple<bool, string?>>((true, null));
        public Task<(bool Success, string? Error)> ChangePasswordAsync(string currentPassword, string newPassword)
        {
            ChangePasswordCalled = true;
            LastCurrentPassword = currentPassword;
            LastNewPassword = newPassword;
            return Task.FromResult<ValueTuple<bool, string?>>((true, null));
        }
    }

    private sealed class FakeUsersService : IUsersService
    {
        public List<UserSummary> Users { get; } = new()
        {
            new UserSummary { Id = 1, Username = "admin", Role = "Admin" },
            new UserSummary { Id = 2, Username = "alice", Role = "User" }
        };
        public bool CreateUserCalled;
        public bool DeleteUserCalled;
        public int LastDeletedId;

        public Task<List<UserSummary>> GetUsersAsync() => Task.FromResult(Users);
        public Task<(bool Success, string? Error)> CreateUserAsync(string username, string password, string role)
        {
            CreateUserCalled = true;
            return Task.FromResult<ValueTuple<bool, string?>>((true, null));
        }
        public Task<(bool Success, string? Error)> UpdateRoleAsync(int userId, string role) =>
            Task.FromResult<ValueTuple<bool, string?>>((true, null));
        public Task<(bool Success, string? Error)> ResetPasswordAsync(int userId, string newPassword) =>
            Task.FromResult<ValueTuple<bool, string?>>((true, null));
        public Task<(bool Success, string? Error)> DeleteUserAsync(int userId)
        {
            DeleteUserCalled = true;
            LastDeletedId = userId;
            return Task.FromResult<ValueTuple<bool, string?>>((true, null));
        }
    }

    private sealed class FakeReportsService : IReportsService
    {
        public DashboardStats Stats = new()
        {
            TotalEmployees = 4,
            TotalDepartments = 5,
            DepartmentBreakdown = new List<DepartmentSummary>
            {
                new DepartmentSummary { DepartmentId = 1, DepartmentName = "IT", EmployeeCount = 1 },
                new DepartmentSummary { DepartmentId = 2, DepartmentName = "HR", EmployeeCount = 1 }
            },
            GenderBreakdown = new List<GenderSummary>
            {
                new GenderSummary { Gender = Gender.Male, Count = 2 },
                new GenderSummary { Gender = Gender.Female, Count = 2 }
            }
        };

        public Task<DashboardStats> GetDashboardStatsAsync(DateTime? from = null, DateTime? to = null) =>
            Task.FromResult(Stats);
        public Task<List<DepartmentSummary>> GetDepartmentSummaryAsync(DateTime? from = null, DateTime? to = null) =>
            Task.FromResult(Stats.DepartmentBreakdown);
        public Task<List<GenderSummary>> GetGenderSummaryAsync(DateTime? from = null, DateTime? to = null) =>
            Task.FromResult(Stats.GenderBreakdown);
        public Task<byte[]> ExportReportsAsync(DateTime? from = null, DateTime? to = null, string format = "csv") =>
            Task.FromResult(System.Text.Encoding.UTF8.GetBytes("Summary\n4,5\n"));
    }

    private sealed class FakeAuditService : IAuditService
    {
        public PagedResult<AuditLog> Logs = new()
        {
            Items = new List<AuditLog>
            {
                new AuditLog { Id = 1, EntityType = "Employee", Action = "Created", CreatedBy = "admin", CreatedAt = DateTime.UtcNow }
            },
            TotalCount = 1,
            PageNumber = 1,
            PageSize = 20
        };

        public Task<PagedResult<AuditLog>> GetAuditLogsAsync(AuditQueryParameters parameters) =>
            Task.FromResult(Logs);
        public Task<AuditFilters> GetFiltersAsync() =>
            Task.FromResult(new AuditFilters
            {
                Actions = new List<string> { "Created", "Updated", "Deleted" },
                EntityTypes = new List<string> { "Employee", "Department" }
            });
        public Task<byte[]> ExportAuditLogsAsync(AuditQueryParameters parameters) =>
            Task.FromResult(System.Text.Encoding.UTF8.GetBytes("Id,CreatedAt,EntityType,Action\n"));
    }

    // ------------------------------------------------------------------
    // Login
    // ------------------------------------------------------------------

    [Fact]
    public void Login_RendersFormAndDemoBlockWhenEnabled()
    {
        var authService = new FakeAuthService();
        Services.AddSingleton<IAuthService>(authService);

        // Enable demo credentials through configuration so the block renders.
        Services.AddSingleton<IConfiguration>(
            new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["DemoCredentials:Enabled"] = "true",
                    ["DemoCredentials:Username"] = "demo",
                    ["DemoCredentials:Password"] = "Demo123!"
                })
                .Build());

        var cut = RenderComponent<Login>();

        Assert.Contains("Sign In", cut.Markup);
        Assert.Contains("Username", cut.Markup);
        Assert.Contains("Password", cut.Markup);
        Assert.Contains("Demo account", cut.Markup);
        Assert.Contains("demo", cut.Markup);
    }

    [Fact]
    public void Login_HidesDemoBlockWhenDisabled()
    {
        var authService = new FakeAuthService();
        Services.AddSingleton<IAuthService>(authService);

        Services.AddSingleton<IConfiguration>(
            new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["DemoCredentials:Enabled"] = "false"
                })
                .Build());

        var cut = RenderComponent<Login>();

        Assert.DoesNotContain("Demo account", cut.Markup);
        Assert.Contains("Sign In", cut.Markup);
    }

    // ------------------------------------------------------------------
    // Register
    // ------------------------------------------------------------------

    [Fact]
    public void Register_RendersForm()
    {
        var authService = new FakeAuthService();
        Services.AddSingleton<IAuthService>(authService);

        var cut = RenderComponent<Register>();

        Assert.Contains("Create an account", cut.Markup);
        Assert.Contains("Username", cut.Markup);
        Assert.Contains("Password", cut.Markup);
        Assert.Contains("Create account", cut.Markup);
    }

    // ------------------------------------------------------------------
    // ChangePassword
    // ------------------------------------------------------------------

    [Fact]
    public void ChangePassword_RendersForm()
    {
        var authService = new FakeAuthService();
        Services.AddSingleton<IAuthService>(authService);

        var cut = RenderComponent<ChangePassword>();

        Assert.Contains("Change Password", cut.Markup);
        Assert.Contains("Current password", cut.Markup);
        Assert.Contains("New password", cut.Markup);
    }

    // ------------------------------------------------------------------
    // UserList
    // ------------------------------------------------------------------

    [Fact]
    public void UserList_RendersUsersAndActions()
    {
        var usersService = new FakeUsersService();
        Services.AddSingleton<IUsersService>(usersService);
        Services.AddSingleton<IAuthService>(new FakeAuthService { Role = "Admin" });

        var cut = RenderComponent<UserList>();

        Assert.Contains("admin", cut.Markup);
        Assert.Contains("alice", cut.Markup);
        Assert.Contains("Admin", cut.Markup);
        Assert.Contains("User", cut.Markup);
    }

    // ------------------------------------------------------------------
    // DepartmentList
    // ------------------------------------------------------------------

    [Fact]
    public void DepartmentList_RendersDepartments()
    {
        var departmentService = new FakeDepartmentService();
        Services.AddSingleton<IDepartmentService>(departmentService);

        var cut = RenderComponent<DepartmentList>();

        Assert.Contains("IT", cut.Markup);
        Assert.Contains("HR", cut.Markup);
        Assert.Contains("Finance", cut.Markup);
    }

    // ------------------------------------------------------------------
    // DepartmentDetails
    // ------------------------------------------------------------------

    [Fact]
    public void DepartmentDetails_RendersDepartmentAndMembers()
    {
        var departmentService = new FakeDepartmentService();
        var employeeService = new FakeEmployeeService();
        Services.AddSingleton<IDepartmentService>(departmentService);
        Services.AddSingleton<IEmployeeService>(employeeService);

        // Navigate to department id 1 which exists in the fake.
        var cut = RenderComponent<DepartmentDetails>(parameters => parameters
            .Add(p => p.Id, 1));

        Assert.Contains("IT", cut.Markup);
    }

    // ------------------------------------------------------------------
    // EditDepartment
    // ------------------------------------------------------------------

    [Fact]
    public void EditDepartment_RendersForm()
    {
        var departmentService = new FakeDepartmentService();
        Services.AddSingleton<IDepartmentService>(departmentService);

        var cut = RenderComponent<EditDepartment>(parameters => parameters
            .Add(p => p.Id, "1"));

        Assert.Contains("Department", cut.Markup);
        Assert.Contains("IT", cut.Markup);
    }

    // ------------------------------------------------------------------
    // Reports
    // ------------------------------------------------------------------

    [Fact]
    public void Reports_RendersDashboard()
    {
        var reportsService = new FakeReportsService();
        Services.AddSingleton<IReportsService>(reportsService);

        var cut = RenderComponent<Reports>();

        Assert.Contains("4", cut.Markup);       // TotalEmployees
        Assert.Contains("5", cut.Markup);       // TotalDepartments
        Assert.Contains("IT", cut.Markup);
        Assert.Contains("HR", cut.Markup);
    }

    // ------------------------------------------------------------------
    // Audit
    // ------------------------------------------------------------------

    [Fact]
    public void Audit_RendersLogTable()
    {
        var auditService = new FakeAuditService();
        Services.AddSingleton<IAuditService>(auditService);
        Services.AddSingleton<IAuthService>(new FakeAuthService { Role = "Admin" });

        var cut = RenderComponent<Audit>();

        Assert.Contains("Employee", cut.Markup);
        Assert.Contains("Created", cut.Markup);
        Assert.Contains("admin", cut.Markup);
    }
}
