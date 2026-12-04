namespace EmployeeManagement.Web.Models;

/// <summary>
/// Credentials submitted to the login endpoint.
/// </summary>
public class LoginRequest
{
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
}
