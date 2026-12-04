using EmployeeManagement.Models;

namespace EmployeeManagement.Api.Services;

/// <summary>
/// Outcome of an account creation. Self-service registrations that provide an
/// email address require verification before the account can sign in.
/// </summary>
public sealed record RegistrationOutcome(
    User? User,
    bool EmailVerificationRequired,
    string? Error = null);

/// <summary>
/// Outcome of a sign-in attempt. <see cref="EmailNotVerified"/> is set when the
/// credentials are correct but the address still needs to be confirmed.
/// </summary>
public sealed record LoginOutcome(
    bool Success,
    AuthTokenPair? Tokens,
    int? UserId,
    string? Role,
    string? Username,
    string? Error,
    bool EmailNotVerified = false);

/// <summary>
/// Authentication service: account lifecycle, email verification, password reset
/// and session revocation.
/// </summary>
public interface IAuthService
{
    Task<RegistrationOutcome> Register(
        string username,
        string password,
        string? email = null,
        string role = "User",
        bool requireEmailVerification = false,
        string? createdByIp = null);

    Task<LoginOutcome> Login(string username, string password, string? createdByIp = null);

    Task<IReadOnlyList<User>> GetUsers();

    Task<User?> GetUser(int userId);

    Task<bool> UpdateRole(int userId, string role);

    Task<bool> DeleteUser(int userId);

    Task<(bool Success, string? Error, AuthTokenPair? Tokens)> ChangePassword(
        int userId,
        string currentPassword,
        string newPassword);

    /// <summary>
    /// Administrative reset: the account keeps its email verification state but
    /// every existing session is revoked.
    /// </summary>
    Task<bool> ResetPassword(int userId, string newPassword);

    /// <summary>
    /// Marks the account matching a single-use verification token as verified.
    /// </summary>
    Task<(bool Success, string? Error, int? UserId)> VerifyEmail(string token);

    /// <summary>
    /// Sends a new verification link when an unverified account matches the
    /// address. Callers must return a generic response to avoid account enumeration.
    /// </summary>
    Task<bool> ResendVerification(string email);

    /// <summary>
    /// Starts the self-service password reset flow. Callers must return a generic
    /// response to avoid account enumeration.
    /// </summary>
    Task<bool> ForgotPassword(string email);

    /// <summary>
    /// Completes a password reset with the single-use token from the email.
    /// </summary>
    Task<(bool Success, string? Error)> ResetPasswordWithToken(string token, string newPassword);

    bool ValidateUsername(string username);

    bool ValidatePassword(string password);
}
