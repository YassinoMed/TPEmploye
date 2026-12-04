using EmployeeManagement.Web.Models;

namespace EmployeeManagement.Web.Services;

public interface IAuthService
{
    Task<bool> IsAuthenticated();
    Task<string?> GetTokenAsync();

    /// <summary>
    /// Returns an access token that is still valid, refreshing it proactively
    /// when it is about to expire. Returns null when the session cannot be
    /// renewed.
    /// </summary>
    Task<string?> GetValidTokenAsync();

    Task<LoginResult> LoginAsync(string username, string password);

    /// <summary>
    /// Rotates the refresh token and stores the new access/refresh pair.
    /// </summary>
    /// <param name="staleAccessToken">
    /// The access token that received a 401. When another caller already rotated
    /// the session, the token changed and no extra rotation is required.
    /// </param>
    Task<bool> TryRefreshTokenAsync(string? staleAccessToken = null);

    Task LogoutAsync();
    Task<string?> GetUsernameAsync();
    Task<string?> GetRoleAsync();

    /// <summary>
    /// Registers a new account. Anonymous registrations always receive the least-privileged role.
    /// Registrations that provide an email address must verify it before signing in.
    /// </summary>
    Task<RegistrationResult> RegisterAsync(string username, string email, string password);

    /// <summary>
    /// Marks the account matching the single-use token as verified.
    /// </summary>
    Task<(bool Success, string? Error)> VerifyEmailAsync(string token);

    /// <summary>
    /// Requests a new verification email. The response is deliberately generic.
    /// </summary>
    Task<(bool Success, string? Error)> ResendVerificationAsync(string email);

    /// <summary>
    /// Starts the self-service password reset flow. The response is deliberately generic.
    /// </summary>
    Task<(bool Success, string? Error)> ForgotPasswordAsync(string email);

    /// <summary>
    /// Completes the password reset with the single-use token from the email.
    /// </summary>
    Task<(bool Success, string? Error)> ResetPasswordAsync(string token, string newPassword);

    /// <summary>
    /// Changes the password of the signed-in user.
    /// </summary>
    Task<(bool Success, string? Error)> ChangePasswordAsync(string currentPassword, string newPassword);
}
