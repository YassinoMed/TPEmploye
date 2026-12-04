using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using EmployeeManagement.Api.Data;
using EmployeeManagement.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace EmployeeManagement.Api.Services;

/// <summary>
/// Issues short-lived access tokens, rotates hashed refresh tokens and enforces
/// revocation through a per-token blacklist plus a per-user validity watermark.
/// </summary>
public sealed class AuthTokenService : IAuthTokenService
{
    public const string IssuedAtMillisecondsClaim = "iat_ms";

    private const int DefaultAccessTokenMinutes = 15;
    private const int DefaultRefreshTokenDays = 7;

    private readonly AppDbContext _dbContext;
    private readonly IConfiguration _configuration;

    public AuthTokenService(AppDbContext dbContext, IConfiguration configuration)
    {
        _dbContext = dbContext;
        _configuration = configuration;
    }

    public async Task<AuthTokenPair> IssueAsync(
        User user,
        string? createdByIp = null,
        string? familyId = null,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var accessTokenMinutes = GetAccessTokenMinutes();
        var refreshTokenDays = GetPositiveInt("Jwt:RefreshTokenDays", DefaultRefreshTokenDays);

        var accessTokenExpiresAt = now.AddMinutes(accessTokenMinutes);
        var refreshTokenExpiresAt = now.AddDays(refreshTokenDays);

        var accessToken = CreateAccessToken(user, now, accessTokenExpiresAt);
        var refreshToken = SecurityTokenGenerator.GenerateToken();

        _dbContext.UserTokens.Add(new UserToken
        {
            UserId = user.Id,
            Type = UserTokenTypes.RefreshToken,
            TokenHash = SecurityTokenGenerator.HashToken(refreshToken),
            FamilyId = string.IsNullOrWhiteSpace(familyId)
                ? Guid.NewGuid().ToString("N")
                : familyId,
            ExpiresAt = refreshTokenExpiresAt,
            CreatedAt = now,
            CreatedByIp = createdByIp
        });

        await _dbContext.SaveChangesAsync(cancellationToken);

        return new AuthTokenPair(
            accessToken,
            refreshToken,
            accessTokenExpiresAt,
            refreshTokenExpiresAt);
    }

    public async Task<RefreshOutcome> RefreshAsync(
        string refreshToken,
        string? createdByIp = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return new RefreshOutcome(false, null, null, "The refresh token is missing.");
        }

        var hash = SecurityTokenGenerator.HashToken(refreshToken);
        var stored = await _dbContext.UserTokens
            .Include(t => t.User)
            .FirstOrDefaultAsync(
                t => t.TokenHash == hash && t.Type == UserTokenTypes.RefreshToken,
                cancellationToken);

        if (stored == null)
        {
            return new RefreshOutcome(false, null, null, "The refresh token is invalid.");
        }

        var now = DateTime.UtcNow;

        // A token that was already rotated (or revoked) must never work again.
        // Its reuse is a strong signal that the token was stolen, so the entire
        // family is revoked and every access token becomes invalid.
        if (stored.ConsumedAt.HasValue || stored.RevokedAt.HasValue)
        {
            await RevokeFamilyAsync(stored.FamilyId, stored.UserId, now, cancellationToken);
            return new RefreshOutcome(
                false,
                null,
                stored.UserId,
                "The refresh token has already been used.",
                ReuseDetected: true);
        }

        if (stored.ExpiresAt <= now)
        {
            stored.RevokedAt = now;
            await _dbContext.SaveChangesAsync(cancellationToken);
            return new RefreshOutcome(false, null, stored.UserId, "The refresh token has expired.");
        }

        var user = stored.User;
        if (user == null)
        {
            return new RefreshOutcome(false, null, stored.UserId, "The account no longer exists.");
        }

        if (!user.EmailConfirmed)
        {
            stored.RevokedAt = now;
            await _dbContext.SaveChangesAsync(cancellationToken);
            return new RefreshOutcome(false, null, user.Id, "The email address is not verified.");
        }

        if (user.TokensValidAfter.HasValue && stored.CreatedAt < user.TokensValidAfter.Value)
        {
            stored.RevokedAt = now;
            await _dbContext.SaveChangesAsync(cancellationToken);
            return new RefreshOutcome(false, null, user.Id, "The session was revoked.");
        }

        // Rotate: the old token is consumed and a new one joins the same family.
        stored.ConsumedAt = now;
        var tokens = await IssueAsync(user, createdByIp, stored.FamilyId, cancellationToken);

        return new RefreshOutcome(true, tokens, user.Id, null);
    }

    public async Task<bool> RevokeRefreshTokenAsync(
        string? refreshToken,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return false;
        }

        var hash = SecurityTokenGenerator.HashToken(refreshToken);
        var stored = await _dbContext.UserTokens.FirstOrDefaultAsync(
            t => t.TokenHash == hash && t.Type == UserTokenTypes.RefreshToken,
            cancellationToken);

        if (stored == null)
        {
            return false;
        }

        if (stored.RevokedAt == null && stored.ConsumedAt == null)
        {
            stored.RevokedAt = DateTime.UtcNow;
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        return true;
    }

    public async Task RevokeAllAsync(
        int userId,
        bool invalidateAccessTokens = true,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;

        var activeTokens = await _dbContext.UserTokens
            .Where(t => t.UserId == userId
                        && t.Type == UserTokenTypes.RefreshToken
                        && t.RevokedAt == null
                        && t.ConsumedAt == null)
            .ToListAsync(cancellationToken);

        foreach (var token in activeTokens)
        {
            token.RevokedAt = now;
        }

        if (invalidateAccessTokens)
        {
            var user = await _dbContext.Users
                .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
            if (user != null)
            {
                user.TokensValidAfter = now;
            }
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task BlacklistAccessTokenAsync(
        int userId,
        string jti,
        DateTime expiresAt,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(jti) || expiresAt <= DateTime.UtcNow)
        {
            return;
        }

        var exists = await _dbContext.RevokedAccessTokens
            .AnyAsync(t => t.UserId == userId && t.Jti == jti, cancellationToken);

        if (exists)
        {
            return;
        }

        _dbContext.RevokedAccessTokens.Add(new RevokedAccessToken
        {
            UserId = userId,
            Jti = jti,
            ExpiresAt = expiresAt,
            RevokedAt = DateTime.UtcNow
        });

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> IsAccessTokenRevokedAsync(
        int userId,
        string jti,
        DateTime issuedAt,
        CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(jti))
        {
            var blacklisted = await _dbContext.RevokedAccessTokens
                .AsNoTracking()
                .AnyAsync(t => t.UserId == userId && t.Jti == jti, cancellationToken);

            if (blacklisted)
            {
                return true;
            }
        }

        var watermark = await _dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.TokensValidAfter)
            .FirstOrDefaultAsync(cancellationToken);

        return watermark.HasValue && issuedAt < watermark.Value;
    }

    public async Task<int> CleanupExpiredAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;

        var expiredTokens = await _dbContext.UserTokens
            .Where(t => t.ExpiresAt < now.AddDays(-1))
            .ToListAsync(cancellationToken);

        var expiredBlacklistEntries = await _dbContext.RevokedAccessTokens
            .Where(t => t.ExpiresAt < now)
            .ToListAsync(cancellationToken);

        if (expiredTokens.Count == 0 && expiredBlacklistEntries.Count == 0)
        {
            return 0;
        }

        _dbContext.UserTokens.RemoveRange(expiredTokens);
        _dbContext.RevokedAccessTokens.RemoveRange(expiredBlacklistEntries);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return expiredTokens.Count + expiredBlacklistEntries.Count;
    }

    private async Task RevokeFamilyAsync(
        string familyId,
        int userId,
        DateTime revokedAt,
        CancellationToken cancellationToken)
    {
        var familyTokens = await _dbContext.UserTokens
            .Where(t => t.FamilyId == familyId
                        && t.RevokedAt == null
                        && t.ConsumedAt == null)
            .ToListAsync(cancellationToken);

        foreach (var token in familyTokens)
        {
            token.RevokedAt = revokedAt;
        }

        var user = await _dbContext.Users
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user != null)
        {
            user.TokensValidAfter = revokedAt;
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    private string CreateAccessToken(User user, DateTime issuedAt, DateTime expiresAt)
    {
        var jwtSection = _configuration.GetSection("Jwt");
        // Same development fallback as the bearer validation in Program.cs: production
        // must provide Jwt__Key through the environment.
        var secret = jwtSection["Key"]
                     ?? "YourSuperSecretKeyThatIsAtLeast32CharactersLong!!";
        var issuer = jwtSection["Issuer"] ?? "EmployeeManagementApi";
        var audience = jwtSection["Audience"] ?? "EmployeeManagementClient";

        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret)),
            SecurityAlgorithms.HmacSha256);

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.Username),
            new Claim(ClaimTypes.Role, user.Role),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
            new Claim(
                JwtRegisteredClaimNames.Iat,
                new DateTimeOffset(issuedAt).ToUnixTimeSeconds().ToString(),
                ClaimValueTypes.Integer64),
            // The standard "iat" claim has second precision, which is not enough
            // to compare an access token with the TokensValidAfter watermark.
            new Claim(
                IssuedAtMillisecondsClaim,
                new DateTimeOffset(issuedAt).ToUnixTimeMilliseconds().ToString(),
                ClaimValueTypes.Integer64)
        };

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            notBefore: issuedAt,
            expires: expiresAt,
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private int GetAccessTokenMinutes()
    {
        var minutes = GetPositiveInt("Jwt:AccessTokenMinutes", 0);
        if (minutes > 0)
        {
            return minutes;
        }

        // Backwards compatibility with the legacy setting.
        return GetPositiveInt("Jwt:ExpiresInMinutes", DefaultAccessTokenMinutes);
    }

    private int GetPositiveInt(string key, int defaultValue)
    {
        var raw = _configuration[key];
        return int.TryParse(raw, out var value) && value > 0 ? value : defaultValue;
    }
}
