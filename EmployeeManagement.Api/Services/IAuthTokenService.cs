using EmployeeManagement.Models;

namespace EmployeeManagement.Api.Services;

/// <summary>
/// Access and refresh tokens issued together at login or rotation time.
/// </summary>
public sealed record AuthTokenPair(
    string AccessToken,
    string RefreshToken,
    DateTime AccessTokenExpiresAt,
    DateTime RefreshTokenExpiresAt);

public sealed record RefreshOutcome(
    bool Success,
    AuthTokenPair? Tokens,
    int? UserId,
    string? Error,
    bool ReuseDetected = false);

/// <summary>
/// Issues, rotates and revokes JWT access tokens and their refresh tokens.
/// </summary>
public interface IAuthTokenService
{
    Task<AuthTokenPair> IssueAsync(
        User user,
        string? createdByIp = null,
        string? familyId = null,
        CancellationToken cancellationToken = default);

    Task<RefreshOutcome> RefreshAsync(
        string refreshToken,
        string? createdByIp = null,
        CancellationToken cancellationToken = default);

    Task<bool> RevokeRefreshTokenAsync(
        string? refreshToken,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Revokes every refresh token owned by the user and (optionally) invalidates
    /// every access token issued so far.
    /// </summary>
    Task RevokeAllAsync(
        int userId,
        bool invalidateAccessTokens = true,
        CancellationToken cancellationToken = default);

    Task BlacklistAccessTokenAsync(
        int userId,
        string jti,
        DateTime expiresAt,
        CancellationToken cancellationToken = default);

    Task<bool> IsAccessTokenRevokedAsync(
        int userId,
        string jti,
        DateTime issuedAt,
        CancellationToken cancellationToken = default);

    Task<int> CleanupExpiredAsync(CancellationToken cancellationToken = default);
}
