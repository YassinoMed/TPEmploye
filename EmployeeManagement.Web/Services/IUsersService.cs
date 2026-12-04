using EmployeeManagement.Models;

namespace EmployeeManagement.Web.Services;

/// <summary>
/// Administrative user management operations exposed by /api/users.
/// </summary>
public interface IUsersService
{
    Task<List<UserSummary>> GetUsersAsync();
    Task<(bool Success, string? Error)> CreateUserAsync(string username, string password, string role);
    Task<(bool Success, string? Error)> UpdateRoleAsync(int userId, string role);
    Task<(bool Success, string? Error)> ResetPasswordAsync(int userId, string newPassword);
    Task<(bool Success, string? Error)> DeleteUserAsync(int userId);
}
