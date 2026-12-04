using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using EmployeeManagement.Api.Services;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.RateLimiting;

namespace EmployeeManagement.Api.Controllers;

/// <summary>
/// Authentication surface: registration with optional email verification,
/// sign-in, rotating refresh tokens, password reset by email and session revocation.
/// </summary>
[Route("api/v{version:apiVersion}/auth")]
[Route("api/auth")]
[ApiVersion("1.0")]
[ApiController]
[EnableRateLimiting("auth")]
public class AuthController : ControllerBase
{
    private const string AuthEntityType = "Auth";

    private readonly IAuthService _authService;
    private readonly IAuthTokenService _authTokenService;
    private readonly IAuditService _auditService;
    private readonly ILogger<AuthController> _logger;

    public AuthController(
        IAuthService authService,
        IAuthTokenService authTokenService,
        IAuditService auditService,
        ILogger<AuthController> logger)
    {
        _authService = authService;
        _authTokenService = authTokenService;
        _auditService = auditService;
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

    private string? ClientIp => HttpContext.Connection.RemoteIpAddress?.ToString();

    private string? ClientUserAgent
    {
        get
        {
            var userAgent = Request.Headers.UserAgent.ToString();
            if (string.IsNullOrWhiteSpace(userAgent))
            {
                return null;
            }

            return userAgent.Length <= 250 ? userAgent : userAgent[..250];
        }
    }

    /// <summary>
    /// Creates a user account. Anonymous registrations that provide an email
    /// address receive the least-privileged role and must verify the address
    /// before signing in. Accounts created by an authenticated administrator are
    /// confirmed immediately.
    /// </summary>
    [HttpPost("register")]
    [AllowAnonymous]
    public async Task<IActionResult> Register([FromBody] RegisterRequest request)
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

            var isAdminCaller = User.Identity?.IsAuthenticated == true && User.IsInRole("Admin");

            // Only an authenticated administrator may choose a role.
            var role = "User";
            if (isAdminCaller && !string.IsNullOrWhiteSpace(request.Role))
            {
                var requestedRole = request.Role.Trim();
                if (!requestedRole.Equals("Admin", StringComparison.OrdinalIgnoreCase)
                    && !requestedRole.Equals("User", StringComparison.OrdinalIgnoreCase))
                {
                    ModelState.AddModelError(nameof(request.Role), "Role must be either 'Admin' or 'User'.");
                    return BadRequest(ModelState);
                }

                role = requestedRole.Equals("Admin", StringComparison.OrdinalIgnoreCase) ? "Admin" : "User";
            }

            var email = SecurityTokenGenerator.NormalizeEmail(request.Email);
            var requireVerification = !isAdminCaller && email != null;

            var outcome = await _authService.Register(
                request.Username,
                request.Password,
                email,
                role,
                requireVerification,
                ClientIp);

            if (outcome.User == null)
            {
                ModelState.AddModelError(nameof(request.Username), outcome.Error ?? "The account could not be created.");
                return BadRequest(ModelState);
            }

            await TryLogAuditAsync(
                AuthEntityType,
                outcome.User.Id,
                "Registered",
                new
                {
                    outcome.User.Username,
                    outcome.User.Email,
                    emailVerificationRequired = outcome.EmailVerificationRequired,
                    ip = ClientIp
                },
                User.Identity?.Name ?? outcome.User.Username);

            return Ok(new
            {
                outcome.User.Id,
                outcome.User.Username,
                outcome.User.Email,
                outcome.User.Role,
                outcome.EmailVerificationRequired,
                Message = outcome.EmailVerificationRequired
                    ? "Account created. Check your inbox and click the verification link to activate it."
                    : "User registered successfully."
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error registering user {Username}.", request.Username);
            return StatusCode(StatusCodes.Status500InternalServerError, "Error registering user.");
        }
    }

    /// <summary>
    /// Changes the password of the signed-in user. Every other session is revoked;
    /// the caller receives a fresh access/refresh pair.
    /// </summary>
    [HttpPost("change-password")]
    [Authorize]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request)
    {
        try
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            var userId = CurrentUserId;
            if (!userId.HasValue)
            {
                return Unauthorized(new { error = "The authenticated user could not be resolved." });
            }

            var (success, error, tokens) = await _authService.ChangePassword(
                userId.Value,
                request.CurrentPassword,
                request.NewPassword);

            if (!success || tokens == null)
            {
                return BadRequest(new { error });
            }

            // The token that performed the change is blacklisted explicitly so it
            // cannot be replayed even within the same second as the watermark.
            await TryBlacklistCurrentTokenAsync(userId.Value);

            await TryLogAuditAsync(
                AuthEntityType,
                userId.Value,
                "PasswordChanged",
                new { changedBy = User.Identity?.Name, ip = ClientIp },
                User.Identity?.Name);

            return Ok(new LoginResponse(
                tokens.AccessToken,
                tokens.RefreshToken,
                tokens.AccessTokenExpiresAt,
                tokens.RefreshTokenExpiresAt,
                User.FindFirstValue(ClaimTypes.Role) ?? "User",
                User.Identity?.Name ?? string.Empty,
                "Password changed successfully."));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error changing password.");
            return StatusCode(StatusCodes.Status500InternalServerError, "Error changing password.");
        }
    }

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ActionResult<LoginResponse>> Login([FromBody] LoginRequest request)
    {
        try
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            var outcome = await _authService.Login(request.Username, request.Password, ClientIp);

            if (!outcome.Success || outcome.Tokens == null)
            {
                await TryLogAuditAsync(
                    AuthEntityType,
                    outcome.UserId ?? 0,
                    "LoginFailed",
                    new
                    {
                        request.Username,
                        reason = outcome.EmailNotVerified ? "EmailNotVerified" : "InvalidCredentials",
                        ip = ClientIp,
                        userAgent = ClientUserAgent
                    },
                    request.Username);

                return Unauthorized(new
                {
                    error = outcome.Error ?? "Invalid username or password.",
                    emailNotVerified = outcome.EmailNotVerified
                });
            }

            await TryLogAuditAsync(
                AuthEntityType,
                outcome.UserId ?? 0,
                "LoginSucceeded",
                new { outcome.Username, ip = ClientIp, userAgent = ClientUserAgent },
                outcome.Username);

            return Ok(new LoginResponse(
                outcome.Tokens.AccessToken,
                outcome.Tokens.RefreshToken,
                outcome.Tokens.AccessTokenExpiresAt,
                outcome.Tokens.RefreshTokenExpiresAt,
                outcome.Role ?? "User",
                outcome.Username ?? request.Username,
                "Login successful."));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error logging in user {Username}.", request.Username);
            return StatusCode(StatusCodes.Status500InternalServerError, "Error logging in.");
        }
    }

    /// <summary>
    /// Rotates the refresh token and returns a new access/refresh pair. Reusing an
    /// already rotated token revokes the whole token family.
    /// </summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    public async Task<ActionResult<LoginResponse>> Refresh([FromBody] RefreshRequest request)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(request.RefreshToken))
            {
                return BadRequest(new { error = "The refresh token is required." });
            }

            var outcome = await _authTokenService.RefreshAsync(request.RefreshToken, ClientIp);

            if (!outcome.Success || outcome.Tokens == null)
            {
                if (outcome.ReuseDetected)
                {
                    await TryLogAuditAsync(
                        AuthEntityType,
                        outcome.UserId ?? 0,
                        "TokenReuse",
                        new { ip = ClientIp, userAgent = ClientUserAgent },
                        null);
                }

                return Unauthorized(new { error = outcome.Error ?? "The refresh token is invalid." });
            }

            var user = outcome.UserId.HasValue
                ? await _authService.GetUser(outcome.UserId.Value)
                : null;

            await TryLogAuditAsync(
                AuthEntityType,
                outcome.UserId ?? 0,
                "TokenRefreshed",
                new { ip = ClientIp },
                user?.Username);

            return Ok(new LoginResponse(
                outcome.Tokens.AccessToken,
                outcome.Tokens.RefreshToken,
                outcome.Tokens.AccessTokenExpiresAt,
                outcome.Tokens.RefreshTokenExpiresAt,
                user?.Role ?? "User",
                user?.Username ?? string.Empty,
                "Token refreshed."));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error refreshing an authentication session.");
            return StatusCode(StatusCodes.Status500InternalServerError, "Error refreshing the session.");
        }
    }

    /// <summary>
    /// Revokes the refresh token and blacklists the current access token. The
    /// endpoint accepts anonymous calls so a stale access token cannot prevent
    /// the refresh token from being revoked.
    /// </summary>
    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] LogoutRequest? request)
    {
        try
        {
            var userId = CurrentUserId;
            if (userId.HasValue)
            {
                await TryBlacklistCurrentTokenAsync(userId.Value);
            }

            await _authTokenService.RevokeRefreshTokenAsync(request?.RefreshToken);

            await TryLogAuditAsync(
                AuthEntityType,
                userId ?? 0,
                "Logout",
                new { ip = ClientIp, userAgent = ClientUserAgent },
                User.Identity?.Name);

            return Ok(new { Message = "Logged out." });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error logging out.");
            return StatusCode(StatusCodes.Status500InternalServerError, "Error logging out.");
        }
    }

    /// <summary>
    /// Revokes every refresh token and invalidates every access token issued so
    /// far for the signed-in account.
    /// </summary>
    [HttpPost("logout-all")]
    [Authorize]
    public async Task<IActionResult> LogoutAll()
    {
        try
        {
            var userId = CurrentUserId;
            if (!userId.HasValue)
            {
                return Unauthorized(new { error = "The authenticated user could not be resolved." });
            }

            await _authTokenService.RevokeAllAsync(userId.Value);

            await TryLogAuditAsync(
                AuthEntityType,
                userId.Value,
                "LogoutAll",
                new { ip = ClientIp, userAgent = ClientUserAgent },
                User.Identity?.Name);

            return Ok(new { Message = "All sessions were revoked." });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error revoking every session.");
            return StatusCode(StatusCodes.Status500InternalServerError, "Error revoking sessions.");
        }
    }

    /// <summary>
    /// Marks the account matching the single-use token as verified.
    /// </summary>
    [HttpPost("verify-email")]
    [AllowAnonymous]
    public async Task<IActionResult> VerifyEmail([FromBody] VerifyEmailRequest request)
    {
        try
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            var (success, error, userId) = await _authService.VerifyEmail(request.Token);

            if (!success)
            {
                return BadRequest(new { error });
            }

            await TryLogAuditAsync(
                AuthEntityType,
                userId ?? 0,
                "EmailVerified",
                new { ip = ClientIp },
                null);

            return Ok(new { Message = "Your email address is verified. You can sign in now." });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error verifying an email address.");
            return StatusCode(StatusCodes.Status500InternalServerError, "Error verifying the email address.");
        }
    }

    /// <summary>
    /// Sends a new verification link. The response is deliberately generic so it
    /// cannot be used to enumerate accounts.
    /// </summary>
    [HttpPost("resend-verification")]
    [AllowAnonymous]
    public async Task<IActionResult> ResendVerification([FromBody] EmailRequest request)
    {
        try
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            var sent = await _authService.ResendVerification(request.Email);
            if (sent)
            {
                await TryLogAuditAsync(
                    AuthEntityType,
                    0,
                    "VerificationSent",
                    new { request.Email, ip = ClientIp },
                    null);
            }

            return Ok(new
            {
                Message = "If an unverified account matches this address, a new verification link has been sent."
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error resending a verification email.");
            return StatusCode(StatusCodes.Status500InternalServerError, "Error resending the verification email.");
        }
    }

    /// <summary>
    /// Starts the self-service password reset. The response is deliberately
    /// generic so it cannot be used to enumerate accounts.
    /// </summary>
    [HttpPost("forgot-password")]
    [AllowAnonymous]
    public async Task<IActionResult> ForgotPassword([FromBody] EmailRequest request)
    {
        try
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            var requested = await _authService.ForgotPassword(request.Email);
            if (requested)
            {
                await TryLogAuditAsync(
                    AuthEntityType,
                    0,
                    "ResetRequested",
                    new { request.Email, ip = ClientIp },
                    null);
            }

            return Ok(new
            {
                Message = "If an account matches this address, a password reset link has been sent."
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error requesting a password reset.");
            return StatusCode(StatusCodes.Status500InternalServerError, "Error requesting the password reset.");
        }
    }

    /// <summary>
    /// Completes a password reset with the single-use token from the email.
    /// </summary>
    [HttpPost("reset-password")]
    [AllowAnonymous]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordWithTokenRequest request)
    {
        try
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            var (success, error) = await _authService.ResetPasswordWithToken(
                request.Token,
                request.NewPassword);

            if (!success)
            {
                return BadRequest(new { error });
            }

            await TryLogAuditAsync(
                AuthEntityType,
                0,
                "PasswordReset",
                new { ip = ClientIp },
                null);

            return Ok(new { Message = "Your password has been reset. You can sign in with the new password." });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error resetting a password.");
            return StatusCode(StatusCodes.Status500InternalServerError, "Error resetting the password.");
        }
    }

    private async Task TryBlacklistCurrentTokenAsync(int userId)
    {
        var jti = FindClaimValue(JwtRegisteredClaimNames.Jti);
        if (string.IsNullOrWhiteSpace(jti))
        {
            return;
        }

        var expiresAt = ReadExpiration();
        if (expiresAt.HasValue)
        {
            await _authTokenService.BlacklistAccessTokenAsync(userId, jti, expiresAt.Value);
        }
    }

    private string? FindClaimValue(string claimType)
    {
        return User.FindFirstValue(claimType)
               ?? User.Claims.FirstOrDefault(c =>
                   c.Type.Equals(claimType, StringComparison.OrdinalIgnoreCase)
                   || c.Type.EndsWith("/" + claimType, StringComparison.OrdinalIgnoreCase))?.Value;
    }

    private DateTime? ReadExpiration()
    {
        // JwtSecurityTokenHandler maps "exp" to ClaimTypes.Expiration by default.
        var raw = FindClaimValue(JwtRegisteredClaimNames.Exp)
                  ?? FindClaimValue(ClaimTypes.Expiration);

        if (long.TryParse(raw, out var seconds))
        {
            return DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime;
        }

        return null;
    }

    private async Task TryLogAuditAsync(
        string entityType,
        int entityId,
        string action,
        object? details,
        string? createdBy)
    {
        try
        {
            var detailsJson = details == null ? null : System.Text.Json.JsonSerializer.Serialize(details);
            await _auditService.LogAsync(entityType, entityId, action, detailsJson, createdBy);
        }
        catch (Exception ex)
        {
            // Auditing must never prevent an authentication operation from completing.
            _logger.LogWarning(ex, "Could not write the '{Action}' audit entry.", action);
        }
    }
}

public class RegisterRequest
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

public class ChangePasswordRequest
{
    [Required(ErrorMessage = "Current password is required.")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Current password must be between 8 and 100 characters.")]
    public string CurrentPassword { get; set; } = string.Empty;

    [Required(ErrorMessage = "New password is required.")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "New password must be between 8 and 100 characters.")]
    public string NewPassword { get; set; } = string.Empty;
}

public class RefreshRequest
{
    [Required(ErrorMessage = "The refresh token is required.")]
    public string RefreshToken { get; set; } = string.Empty;
}

public class LogoutRequest
{
    public string? RefreshToken { get; set; }
}

public class VerifyEmailRequest
{
    [Required(ErrorMessage = "The verification token is required.")]
    public string Token { get; set; } = string.Empty;
}

public class EmailRequest
{
    [Required(ErrorMessage = "Email is required.")]
    [EmailAddress(ErrorMessage = "The email address is not valid.")]
    [StringLength(254, ErrorMessage = "Email must not exceed 254 characters.")]
    public string Email { get; set; } = string.Empty;
}

public class ResetPasswordWithTokenRequest
{
    [Required(ErrorMessage = "The reset token is required.")]
    public string Token { get; set; } = string.Empty;

    [Required(ErrorMessage = "New password is required.")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "New password must be between 8 and 100 characters.")]
    public string NewPassword { get; set; } = string.Empty;
}

public record LoginRequest(string Username, string Password);

public record LoginResponse(
    string Token,
    string RefreshToken,
    DateTime AccessTokenExpiresAt,
    DateTime RefreshTokenExpiresAt,
    string Role,
    string Username,
    string Message);
