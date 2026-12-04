namespace EmployeeManagement.Models;

/// <summary>
/// Safe projection of an application user (never exposes the password hash).
/// </summary>
public class UserSummary
{
    public int Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string Role { get; set; } = "User";
    public bool EmailConfirmed { get; set; }
}
