using EmployeeManagement.Models;
using EmployeeManagement.Web.Models;
using EmployeeManagement.Web.Services;

namespace EmployeeManagement.Tests;

/// <summary>
/// Localization stub that returns the requested key. The components under test
/// therefore expose stable, human readable text that the assertions can rely
/// on without depending on the translation tables.
/// </summary>
internal sealed class TestLocalizationService : ILocalizationService
{
    public Task<string> GetString(string key, params object[] args) =>
        Task.FromResult(args.Length == 0 ? key : string.Format(key, args));

    public Task<IReadOnlyDictionary<string, string>> GetStrings(params string[] keys) =>
        Task.FromResult<IReadOnlyDictionary<string, string>>(
            keys.ToDictionary(key => key, key => key, StringComparer.OrdinalIgnoreCase));

    public Task<string> GetCurrentCultureAsync() => Task.FromResult("en");

    public Task SetCultureAsync(string culture) => Task.CompletedTask;

    public Task<IEnumerable<string>> GetSupportedCulturesAsync() =>
        Task.FromResult<IEnumerable<string>>(new[] { "en", "fr" });
}

/// <summary>
/// Authentication stub whose outcomes are configured by the test.
/// </summary>
internal sealed class FakeAuthService : IAuthService
{
    public string Username { get; set; } = "admin";
    public string Role { get; set; } = "Admin";
    public string Token { get; set; } = "fake-token";

    public LoginResult LoginOutcome { get; set; } = new() { Success = true };

    public RegistrationResult RegistrationOutcome { get; set; } = new()
    {
        Success = true,
        EmailVerificationRequired = true
    };

    public (bool Success, string? Error) ChangePasswordOutcome { get; set; } = (true, null);

    public string? LastLoginUsername { get; private set; }
    public string? LastLoginPassword { get; private set; }
    public string? LastRegistrationUsername { get; private set; }
    public string? LastRegistrationEmail { get; private set; }
    public string? LastRegistrationPassword { get; private set; }
    public string? LastCurrentPassword { get; private set; }
    public string? LastNewPassword { get; private set; }
    public bool LoggedOut { get; private set; }
    public int RefreshAttempts { get; private set; }

    public Task<bool> IsAuthenticated() => Task.FromResult(!string.IsNullOrWhiteSpace(Token));

    public Task<string?> GetTokenAsync() => Task.FromResult<string?>(Token);

    public Task<string?> GetValidTokenAsync() => Task.FromResult<string?>(Token);

    public Task<LoginResult> LoginAsync(string username, string password)
    {
        LastLoginUsername = username;
        LastLoginPassword = password;
        return Task.FromResult(LoginOutcome);
    }

    public Task<bool> TryRefreshTokenAsync(string? staleAccessToken = null)
    {
        RefreshAttempts++;
        return Task.FromResult(true);
    }

    public Task LogoutAsync()
    {
        LoggedOut = true;
        return Task.CompletedTask;
    }

    public Task<string?> GetUsernameAsync() => Task.FromResult<string?>(Username);

    public Task<string?> GetRoleAsync() => Task.FromResult<string?>(Role);

    public Task<RegistrationResult> RegisterAsync(string username, string email, string password)
    {
        LastRegistrationUsername = username;
        LastRegistrationEmail = email;
        LastRegistrationPassword = password;
        return Task.FromResult(RegistrationOutcome);
    }

    public Task<(bool Success, string? Error)> VerifyEmailAsync(string token) =>
        Task.FromResult<(bool, string?)>((true, null));

    public Task<(bool Success, string? Error)> ResendVerificationAsync(string email) =>
        Task.FromResult<(bool, string?)>((true, null));

    public Task<(bool Success, string? Error)> ForgotPasswordAsync(string email) =>
        Task.FromResult<(bool, string?)>((true, null));

    public Task<(bool Success, string? Error)> ResetPasswordAsync(string token, string newPassword) =>
        Task.FromResult<(bool, string?)>((true, null));

    public Task<(bool Success, string? Error)> ChangePasswordAsync(string currentPassword, string newPassword)
    {
        LastCurrentPassword = currentPassword;
        LastNewPassword = newPassword;
        return Task.FromResult(ChangePasswordOutcome);
    }
}

/// <summary>
/// In-memory user administration stub.
/// </summary>
internal sealed class FakeUsersService : IUsersService
{
    public List<UserSummary> Users { get; } = new()
    {
        new UserSummary { Id = 1, Username = "admin", Role = "Admin", EmailConfirmed = true },
        new UserSummary { Id = 2, Username = "jane", Role = "User" },
        new UserSummary { Id = 3, Username = "bob", Role = "User" }
    };

    public (bool Success, string? Error) CreateOutcome { get; set; } = (true, null);
    public (bool Success, string? Error) UpdateRoleOutcome { get; set; } = (true, null);
    public (bool Success, string? Error) ResetPasswordOutcome { get; set; } = (true, null);
    public (bool Success, string? Error) DeleteOutcome { get; set; } = (true, null);

    public string? LastCreatedUsername { get; private set; }
    public string? LastCreatedPassword { get; private set; }
    public string? LastCreatedRole { get; private set; }
    public int? LastRoleUserId { get; private set; }
    public string? LastRole { get; private set; }
    public int? LastResetUserId { get; private set; }
    public string? LastResetPassword { get; private set; }
    public int? LastDeletedUserId { get; private set; }

    public Task<List<UserSummary>> GetUsersAsync() => Task.FromResult(Users.ToList());

    public Task<(bool Success, string? Error)> CreateUserAsync(string username, string password, string role)
    {
        LastCreatedUsername = username;
        LastCreatedPassword = password;
        LastCreatedRole = role;

        if (!CreateOutcome.Success)
        {
            return Task.FromResult(CreateOutcome);
        }

        if (Users.Any(u => u.Username.Equals(username, StringComparison.OrdinalIgnoreCase)))
        {
            return Task.FromResult<(bool, string?)>((false, "Username already exists."));
        }

        Users.Add(new UserSummary
        {
            Id = Users.Count == 0 ? 1 : Users.Max(u => u.Id) + 1,
            Username = username,
            Role = role
        });

        return Task.FromResult(CreateOutcome);
    }

    public Task<(bool Success, string? Error)> UpdateRoleAsync(int userId, string role)
    {
        LastRoleUserId = userId;
        LastRole = role;

        var user = Users.FirstOrDefault(u => u.Id == userId);
        if (user is not null)
        {
            user.Role = role;
        }

        return Task.FromResult(UpdateRoleOutcome);
    }

    public Task<(bool Success, string? Error)> ResetPasswordAsync(int userId, string newPassword)
    {
        LastResetUserId = userId;
        LastResetPassword = newPassword;
        return Task.FromResult(ResetPasswordOutcome);
    }

    public Task<(bool Success, string? Error)> DeleteUserAsync(int userId)
    {
        LastDeletedUserId = userId;

        if (!DeleteOutcome.Success)
        {
            return Task.FromResult(DeleteOutcome);
        }

        Users.RemoveAll(u => u.Id == userId);
        return Task.FromResult(DeleteOutcome);
    }
}

/// <summary>
/// Dashboard and export stub for the reports page.
/// </summary>
internal sealed class FakeReportsService : IReportsService
{
    public DashboardStats Stats { get; set; } = new()
    {
        TotalEmployees = 42,
        TotalDepartments = 3
    };

    public List<DepartmentSummary> Departments { get; set; } = new()
    {
        new DepartmentSummary { DepartmentId = 1, DepartmentName = "IT", EmployeeCount = 20 },
        new DepartmentSummary { DepartmentId = 2, DepartmentName = "HR", EmployeeCount = 12 }
    };

    public List<GenderSummary> Genders { get; set; } = new()
    {
        new GenderSummary { Gender = Gender.Male, Count = 22 },
        new GenderSummary { Gender = Gender.Female, Count = 20 }
    };

    public bool ThrowOnLoad { get; set; }

    public string? LastExportFormat { get; private set; }
    public DateTime? LastFrom { get; private set; }
    public DateTime? LastTo { get; private set; }

    public Task<DashboardStats> GetDashboardStatsAsync(DateTime? from = null, DateTime? to = null)
    {
        if (ThrowOnLoad)
        {
            throw new InvalidOperationException("The reports service is unavailable.");
        }

        LastFrom = from;
        LastTo = to;
        return Task.FromResult(Stats);
    }

    public Task<List<DepartmentSummary>> GetDepartmentSummaryAsync(DateTime? from = null, DateTime? to = null)
    {
        if (ThrowOnLoad)
        {
            throw new InvalidOperationException("The reports service is unavailable.");
        }

        return Task.FromResult(Departments);
    }

    public Task<List<GenderSummary>> GetGenderSummaryAsync(DateTime? from = null, DateTime? to = null)
    {
        if (ThrowOnLoad)
        {
            throw new InvalidOperationException("The reports service is unavailable.");
        }

        return Task.FromResult(Genders);
    }

    public Task<byte[]> ExportReportsAsync(DateTime? from = null, DateTime? to = null, string format = "csv")
    {
        LastExportFormat = format;
        LastFrom = from;
        LastTo = to;
        return Task.FromResult(System.Text.Encoding.UTF8.GetBytes("Id,Name\n1,IT\n"));
    }
}

/// <summary>
/// Audit trail stub with filtering and paging.
/// </summary>
internal sealed class FakeAuditService : IAuditService
{
    public List<AuditLog> Logs { get; } = new()
    {
        new AuditLog
        {
            Id = 1,
            EntityType = "Employee",
            EntityId = 1,
            Action = "Created",
            Details = "John Hastings",
            CreatedBy = "admin",
            CreatedAt = new DateTime(2026, 11, 30, 9, 15, 0, DateTimeKind.Utc)
        },
        new AuditLog
        {
            Id = 2,
            EntityType = "Department",
            EntityId = 2,
            Action = "Updated",
            Details = "HR",
            CreatedBy = "jane",
            CreatedAt = new DateTime(2026, 11, 30, 10, 20, 0, DateTimeKind.Utc)
        },
        new AuditLog
        {
            Id = 3,
            EntityType = "Employee",
            EntityId = 2,
            Action = "Updated",
            Details = "Sara Longway",
            CreatedBy = "admin",
            CreatedAt = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc)
        }
    };

    public AuditFilters Filters { get; set; } = new()
    {
        Actions = new List<string> { "Created", "Updated" },
        EntityTypes = new List<string> { "Employee", "Department" }
    };

    public AuditQueryParameters? LastQuery { get; private set; }
    public bool ThrowOnLoad { get; set; }

    public Task<PagedResult<AuditLog>> GetAuditLogsAsync(AuditQueryParameters parameters)
    {
        if (ThrowOnLoad)
        {
            throw new InvalidOperationException("The audit service is unavailable.");
        }

        LastQuery = parameters;

        IEnumerable<AuditLog> query = Logs;

        if (!string.IsNullOrWhiteSpace(parameters.EntityType))
        {
            query = query.Where(l => l.EntityType == parameters.EntityType);
        }

        if (!string.IsNullOrWhiteSpace(parameters.Action))
        {
            query = query.Where(l => l.Action == parameters.Action);
        }

        if (!string.IsNullOrWhiteSpace(parameters.CreatedBy))
        {
            query = query.Where(l => string.Equals(l.CreatedBy, parameters.CreatedBy, StringComparison.OrdinalIgnoreCase));
        }

        if (parameters.From.HasValue)
        {
            query = query.Where(l => l.CreatedAt >= parameters.From.Value);
        }

        if (parameters.To.HasValue)
        {
            query = query.Where(l => l.CreatedAt <= parameters.To.Value);
        }

        var materialized = query.OrderBy(l => l.Id).ToList();

        return Task.FromResult(new PagedResult<AuditLog>
        {
            Items = materialized.Skip((parameters.PageNumber - 1) * parameters.PageSize)
                .Take(parameters.PageSize).ToList(),
            TotalCount = materialized.Count,
            PageNumber = parameters.PageNumber,
            PageSize = parameters.PageSize
        });
    }

    public Task<AuditFilters> GetFiltersAsync() => Task.FromResult(Filters);

    public Task<byte[]> ExportAuditLogsAsync(AuditQueryParameters parameters)
    {
        LastQuery = parameters;
        return Task.FromResult(System.Text.Encoding.UTF8.GetBytes("Id,Action\n1,Created\n"));
    }
}
