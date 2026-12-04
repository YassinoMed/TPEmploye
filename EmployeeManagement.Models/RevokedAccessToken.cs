namespace EmployeeManagement.Models;

/// <summary>
/// Access token identifiers revoked before their natural expiration. The JWT
/// middleware checks this list on every authenticated request.
/// </summary>
public class RevokedAccessToken
{
    public int Id { get; set; }

    public int UserId { get; set; }

    /// <summary>
    /// The <c>jti</c> claim of the revoked access token.
    /// </summary>
    public string Jti { get; set; } = string.Empty;

    public DateTime ExpiresAt { get; set; }

    public DateTime RevokedAt { get; set; } = DateTime.UtcNow;
}
