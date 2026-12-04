using System.Security.Cryptography;
using System.Text;

namespace EmployeeManagement.Api.Services;

/// <summary>
/// Generates URL-safe random tokens and stores only their SHA-256 hash.
/// </summary>
public static class SecurityTokenGenerator
{
    private const int TokenSizeBytes = 32;

    public static string GenerateToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(TokenSizeBytes);
        return Convert.ToBase64String(bytes)
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');
    }

    public static string HashToken(string token)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    public static string? NormalizeEmail(string? email)
    {
        return string.IsNullOrWhiteSpace(email)
            ? null
            : email.Trim().ToLowerInvariant();
    }
}
