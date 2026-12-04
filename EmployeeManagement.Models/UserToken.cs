namespace EmployeeManagement.Models;

/// <summary>
/// A hashed single-use token: email verification, password reset or refresh token.
/// Only the SHA-256 hash is persisted so a database leak cannot be replayed.
/// </summary>
public class UserToken
{
    public int Id { get; set; }

    public int UserId { get; set; }

    public User? User { get; set; }

    /// <summary>
    /// One of <see cref="UserTokenTypes"/>.
    /// </summary>
    public string Type { get; set; } = string.Empty;

    /// <summary>
    /// SHA-256 hash (hex) of the raw token sent to the user.
    /// </summary>
    public string TokenHash { get; set; } = string.Empty;

    /// <summary>
    /// Refresh tokens rotate inside the same family. Presenting an already
    /// consumed token revokes the whole family (reuse detection).
    /// </summary>
    public string FamilyId { get; set; } = string.Empty;

    public DateTime ExpiresAt { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? RevokedAt { get; set; }

    public DateTime? ConsumedAt { get; set; }

    public string? CreatedByIp { get; set; }
}
