using System.ComponentModel.DataAnnotations;

namespace EmployeeManagement.Models;

/// <summary>
/// Represents an application user for authentication and authorization.
/// </summary>
public class User
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Username is required.")]
    [StringLength(50, MinimumLength = 3, ErrorMessage = "Username must be between 3 and 50 characters.")]
    public string Username { get; set; } = string.Empty;

    /// <summary>
    /// Optional unique email address. It is required for self-service registrations
    /// because the account must be verified through an email link.
    /// </summary>
    [EmailAddress(ErrorMessage = "The email address is not valid.")]
    [StringLength(254, ErrorMessage = "Email must not exceed 254 characters.")]
    public string? Email { get; set; }

    [Required(ErrorMessage = "Password is required.")]
    [StringLength(100, MinimumLength = 6, ErrorMessage = "Password must be between 6 and 100 characters.")]
    public string PasswordHash { get; set; } = string.Empty;

    [Required(ErrorMessage = "Role is required.")]
    [StringLength(20, ErrorMessage = "Role must not exceed 20 characters.")]
    public string Role { get; set; } = "User"; // "Admin" or "User"

    /// <summary>
    /// False until the owner of the address clicks the verification link.
    /// Accounts created by an administrator are verified immediately.
    /// </summary>
    public bool EmailConfirmed { get; set; }

    public DateTime? EmailConfirmedAt { get; set; }

    /// <summary>
    /// Every access token issued before this instant is rejected. Password changes,
    /// password resets and "logout everywhere" bump this watermark.
    /// </summary>
    public DateTime? TokensValidAfter { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
