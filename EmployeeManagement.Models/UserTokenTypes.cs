namespace EmployeeManagement.Models;

/// <summary>
/// Kinds of single-use tokens stored for an account.
/// </summary>
public static class UserTokenTypes
{
    public const string EmailVerification = "EmailVerification";
    public const string PasswordReset = "PasswordReset";
    public const string RefreshToken = "RefreshToken";
}
