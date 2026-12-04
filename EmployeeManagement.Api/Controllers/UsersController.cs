using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using EmployeeManagement.Api.Services;
using EmployeeManagement.Models;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EmployeeManagement.Api.Controllers;

/// <summary>
/// Administrative user management: list, create, change role, reset password and delete.
/// Accounts created here are confirmed immediately; the self-service reset flow lives
/// in <see cref="AuthController"/>.
/// </summary>
[Route("api/v{version:apiVersion}/users")]
[Route("api/users")]
[ApiVersion("1.0")]
[ApiController]
[Authorize(Policy = "AdminOnly")]
public class UsersController : ControllerBase
{
    private const string AdminRole = "Admin";
    private const string UserRole = "User";

    private readonly IAuthService _authService;
    private readonly ILogger<UsersController> _logger;

    public UsersController(IAuthService authService, ILogger<UsersController> logger)
    {
        _authService = authService;
        _logger = logger;
    }

    private int? CurrentUserId
    {
        get
        {
            var value = User.FindFirstValue(ClaimTypes.NameIdentifier);
            return int.TryParse(value, out var id) ? id : null;
        }
    }

    private static UserSummary ToSummary(User user) => new()
    {
        Id = user.Id,
        Username = user.Username,
        Email = user.Email,
        Role = user.Role,
        EmailConfirmed = user.EmailConfirmed
    };

    private static bool IsValidRole(string? role)
    {
        return !string.IsNullOrWhiteSpace(role)
            && (role.Equals(AdminRole, StringComparison.OrdinalIgnoreCase)
                || role.Equals(UserRole, StringComparison.OrdinalIgnoreCase));
    }

    private static string NormalizeRole(string role)
    {
        return role.Equals(AdminRole, StringComparison.OrdinalIgnoreCase) ? AdminRole : UserRole;
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<UserSummary>>> GetUsers()
    {
        try
        {
            var users = await _authService.GetUsers();
            return Ok(users.Select(ToSummary));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error listing users.");
            return StatusCode(StatusCodes.Status500InternalServerError, "Error listing users.");
        }
    }

    [HttpPost]
    public async Task<ActionResult<UserSummary>> CreateUser([FromBody] CreateUserRequest request)
    {
        try
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            if (!_authService.ValidateUsername(request.Username))
            {
                ModelState.AddModelError(nameof(request.Username),
                    "Username must be 3-50 characters and contain only letters, digits, underscores, or hyphens.");
                return BadRequest(ModelState);
            }

            if (!_authService.ValidatePassword(request.Password))
            {
                ModelState.AddModelError(nameof(request.Password),
                    "Password must be 8-100 characters and contain at least one letter and one digit.");
                return BadRequest(ModelState);
            }

            if (request.Role != null && !IsValidRole(request.Role))
            {
                ModelState.AddModelError(nameof(request.Role), "Role must be either 'Admin' or 'User'.");
                return BadRequest(ModelState);
            }

            var role = request.Role == null ? UserRole : NormalizeRole(request.Role);
            var outcome = await _authService.Register(
                request.Username,
                request.Password,
                request.Email,
                role,
                requireEmailVerification: false);

            if (outcome.User == null)
            {
                return Conflict(new { error = outcome.Error ?? $"Username '{request.Username}' is already taken." });
            }

            return CreatedAtAction(nameof(GetUsers), new { id = outcome.User.Id }, ToSummary(outcome.User));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating user {Username}.", request.Username);
            return StatusCode(StatusCodes.Status500InternalServerError, "Error creating user.");
        }
    }

    [HttpPut("{id:int}/role")]
    public async Task<IActionResult> UpdateRole(int id, [FromBody] UpdateRoleRequest request)
    {
        try
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            if (!IsValidRole(request.Role))
            {
                return BadRequest(new { error = "Role must be either 'Admin' or 'User'." });
            }

            var user = await _authService.GetUser(id);
            if (user == null)
            {
                return NotFound(new { error = $"User with ID {id} was not found." });
            }

            var newRole = NormalizeRole(request.Role);

            if (CurrentUserId == id && newRole != AdminRole)
            {
                return BadRequest(new { error = "You cannot remove your own administrator role." });
            }

            if (user.Role == AdminRole && newRole != AdminRole)
            {
                var admins = (await _authService.GetUsers()).Count(u => u.Role == AdminRole);
                if (admins <= 1)
                {
                    return BadRequest(new { error = "At least one administrator account must remain." });
                }
            }

            if (!await _authService.UpdateRole(id, newRole))
            {
                return NotFound(new { error = $"User with ID {id} was not found." });
            }

            return Ok(new { Message = "Role updated successfully." });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating role for user {UserId}.", id);
            return StatusCode(StatusCodes.Status500InternalServerError, "Error updating role.");
        }
    }

    /// <summary>
    /// Resets the password of an account. Reserved for a signed-in administrator
    /// ([Authorize(Policy = "AdminOnly")] on the controller); every existing session
    /// of the target account is revoked.
    /// </summary>
    [HttpPost("{id:int}/reset-password")]
    public async Task<IActionResult> ResetPassword(int id, [FromBody] ResetPasswordRequest request)
    {
        try
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            if (!_authService.ValidatePassword(request.NewPassword))
            {
                return BadRequest(new
                {
                    error = "Password must be 8-100 characters and contain at least one letter and one digit."
                });
            }

            if (await _authService.GetUser(id) == null)
            {
                return NotFound(new { error = $"User with ID {id} was not found." });
            }

            if (!await _authService.ResetPassword(id, request.NewPassword))
            {
                return BadRequest(new { error = "The password could not be reset." });
            }

            return Ok(new { Message = "Password reset successfully." });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error resetting password for user {UserId}.", id);
            return StatusCode(StatusCodes.Status500InternalServerError, "Error resetting password.");
        }
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> DeleteUser(int id)
    {
        try
        {
            if (CurrentUserId == id)
            {
                return BadRequest(new { error = "You cannot delete your own account." });
            }

            var user = await _authService.GetUser(id);
            if (user == null)
            {
                return NotFound(new { error = $"User with ID {id} was not found." });
            }

            if (user.Role == AdminRole)
            {
                var admins = (await _authService.GetUsers()).Count(u => u.Role == AdminRole);
                if (admins <= 1)
                {
                    return BadRequest(new { error = "At least one administrator account must remain." });
                }
            }

            if (!await _authService.DeleteUser(id))
            {
                return NotFound(new { error = $"User with ID {id} was not found." });
            }

            return Ok(new { Message = "User deleted successfully." });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting user for user {UserId}.", id);
            return StatusCode(StatusCodes.Status500InternalServerError, "Error deleting user.");
        }
    }
}

public class CreateUserRequest
{
    [Required(ErrorMessage = "Username is required.")]
    [StringLength(50, MinimumLength = 3, ErrorMessage = "Username must be between 3 and 50 characters.")]
    public string Username { get; set; } = string.Empty;

    [EmailAddress(ErrorMessage = "The email address is not valid.")]
    [StringLength(254, ErrorMessage = "Email must not exceed 254 characters.")]
    public string? Email { get; set; }

    [Required(ErrorMessage = "Password is required.")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Password must be between 8 and 100 characters.")]
    public string Password { get; set; } = string.Empty;

    public string? Role { get; set; }
}

public class UpdateRoleRequest
{
    [Required(ErrorMessage = "Role is required.")]
    public string Role { get; set; } = string.Empty;
}

public class ResetPasswordRequest
{
    [Required(ErrorMessage = "New password is required.")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "New password must be between 8 and 100 characters.")]
    public string NewPassword { get; set; } = string.Empty;
}
