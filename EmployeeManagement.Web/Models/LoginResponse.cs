namespace EmployeeManagement.Web.Models;

/// <summary>
/// Response returned by the /api/auth/login endpoint. The access token is short
/// lived and is paired with a rotating refresh token.
/// </summary>
public class LoginResponse
{
    public string Token { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string? RefreshToken { get; set; }
    public DateTime? AccessTokenExpiresAt { get; set; }
    public DateTime? RefreshTokenExpiresAt { get; set; }
}

/// <summary>
/// Outcome of a sign-in attempt. A failed sign-in may still need a specific
/// message, for example when the account exists but the email is not verified.
/// </summary>
public class LoginResult
{
    public bool Success { get; init; }
    public bool EmailNotVerified { get; init; }
    public string? Error { get; init; }
    public LoginResponse? Response { get; init; }
}

/// <summary>
/// Outcome of an account registration. Self-service registrations that provide
/// an email address must be verified before the account can sign in.
/// </summary>
public class RegistrationResult
{
    public bool Success { get; init; }
    public bool EmailVerificationRequired { get; init; }
    public string? Error { get; init; }
    public string? Message { get; init; }
}
