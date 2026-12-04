using System.Security.Cryptography;
using System.Text;
using EmployeeManagement.Api.Data;
using EmployeeManagement.Models;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagement.Api.Services;

/// <summary>
/// Account lifecycle service: registration with optional email verification,
/// sign-in, password changes/resets and single-use token validation.
/// </summary>
public sealed class AuthService : IAuthService
{
    private const int Pbkdf2Iterations = 100_000;
    private const int SaltSizeBytes = 16;
    private const int HashSizeBytes = 32;
    private const string Pbkdf2Prefix = "PBKDF2$SHA256$";

    private readonly AppDbContext _dbContext;
    private readonly IConfiguration _configuration;
    private readonly IAuthTokenService _authTokenService;
    private readonly IAccountEmailService _accountEmailService;
    private readonly ILogger<AuthService> _logger;

    public AuthService(
        AppDbContext dbContext,
        IConfiguration configuration,
        IAuthTokenService authTokenService,
        IAccountEmailService accountEmailService,
        ILogger<AuthService> logger)
    {
        _dbContext = dbContext;
        _configuration = configuration;
        _authTokenService = authTokenService;
        _accountEmailService = accountEmailService;
        _logger = logger;
    }

    public async Task<RegistrationOutcome> Register(
        string username,
        string password,
        string? email = null,
        string role = "User",
        bool requireEmailVerification = false,
        string? createdByIp = null)
    {
        var normalizedUsername = username.Trim();
        var normalizedEmail = SecurityTokenGenerator.NormalizeEmail(email);

        if (await _dbContext.Users.AnyAsync(u =>
                u.Username.ToLower() == normalizedUsername.ToLower()))
        {
            return new RegistrationOutcome(
                null,
                false,
                $"Username '{normalizedUsername}' is already taken.");
        }

        if (normalizedEmail != null && await _dbContext.Users.AnyAsync(u =>
                u.Email != null && u.Email.ToLower() == normalizedEmail))
        {
            return new RegistrationOutcome(
                null,
                false,
                "An account already uses this email address.");
        }

        // Only self-service registrations that supply an address must confirm it.
        // Accounts without an email (admin-created or legacy) stay active immediately.
        var verificationRequired = requireEmailVerification && normalizedEmail != null;
        var now = DateTime.UtcNow;

        var user = new User
        {
            Username = normalizedUsername,
            Email = normalizedEmail,
            Role = role,
            PasswordHash = HashPassword(password),
            EmailConfirmed = !verificationRequired,
            EmailConfirmedAt = verificationRequired ? null : now,
            CreatedAt = now
        };

        _dbContext.Users.Add(user);
        await _dbContext.SaveChangesAsync();

        if (verificationRequired)
        {
            await SendVerificationEmailAsync(user, createdByIp);
        }

        return new RegistrationOutcome(user, verificationRequired);
    }

    public async Task<LoginOutcome> Login(
        string username,
        string password,
        string? createdByIp = null)
    {
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        {
            return new LoginOutcome(false, null, null, null, null, "Invalid username or password.");
        }

        var normalizedUsername = username.Trim().ToLower();
        var user = await _dbContext.Users
            .FirstOrDefaultAsync(u => u.Username.ToLower() == normalizedUsername);

        if (user == null || !VerifyPassword(password, user.PasswordHash))
        {
            return new LoginOutcome(false, null, null, null, null, "Invalid username or password.");
        }

        // Transparently upgrade hashes created by the legacy HMAC-SHA256 scheme.
        if (!IsPbkdf2Hash(user.PasswordHash))
        {
            user.PasswordHash = HashPassword(password);
            await _dbContext.SaveChangesAsync();
        }

        if (!user.EmailConfirmed)
        {
            return new LoginOutcome(
                false,
                null,
                user.Id,
                null,
                user.Username,
                "Your email address is not verified. Check your inbox to activate your account.",
                EmailNotVerified: true);
        }

        var tokens = await _authTokenService.IssueAsync(user, createdByIp);
        return new LoginOutcome(true, tokens, user.Id, user.Role, user.Username, null);
    }

    public async Task<IReadOnlyList<User>> GetUsers()
    {
        return await _dbContext.Users
            .AsNoTracking()
            .OrderBy(u => u.Username)
            .ToListAsync();
    }

    public async Task<User?> GetUser(int userId)
    {
        return await _dbContext.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == userId);
    }

    public async Task<bool> UpdateRole(int userId, string role)
    {
        var user = await _dbContext.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user == null)
        {
            return false;
        }

        user.Role = role;
        await _dbContext.SaveChangesAsync();
        return true;
    }

    public async Task<bool> DeleteUser(int userId)
    {
        var user = await _dbContext.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user == null)
        {
            return false;
        }

        _dbContext.Users.Remove(user);
        await _dbContext.SaveChangesAsync();
        return true;
    }

    public async Task<(bool Success, string? Error, AuthTokenPair? Tokens)> ChangePassword(
        int userId,
        string currentPassword,
        string newPassword)
    {
        var user = await _dbContext.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user == null)
        {
            return (false, "User was not found.", null);
        }

        if (!VerifyPassword(currentPassword, user.PasswordHash))
        {
            return (false, "The current password is incorrect.", null);
        }

        if (!ValidatePassword(newPassword))
        {
            return (false, "Password must be 8-100 characters and contain at least one letter and one digit.", null);
        }

        if (VerifyPassword(newPassword, user.PasswordHash))
        {
            return (false, "The new password must be different from the current password.", null);
        }

        user.PasswordHash = HashPassword(newPassword);
        await _dbContext.SaveChangesAsync();

        // A password change closes every other session; the caller receives a
        // fresh pair so the browser that performed the change stays signed in.
        await _authTokenService.RevokeAllAsync(userId);
        var tokens = await _authTokenService.IssueAsync(user);

        return (true, null, tokens);
    }

    public async Task<bool> ResetPassword(int userId, string newPassword)
    {
        var user = await _dbContext.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user == null || !ValidatePassword(newPassword))
        {
            return false;
        }

        user.PasswordHash = HashPassword(newPassword);
        await _dbContext.SaveChangesAsync();

        await _authTokenService.RevokeAllAsync(userId);
        return true;
    }

    public async Task<(bool Success, string? Error, int? UserId)> VerifyEmail(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return (false, "The verification link is invalid or has expired.", null);
        }

        var hash = SecurityTokenGenerator.HashToken(token);
        var stored = await _dbContext.UserTokens
            .Include(t => t.User)
            .FirstOrDefaultAsync(t => t.TokenHash == hash && t.Type == UserTokenTypes.EmailVerification);

        if (stored == null)
        {
            return (false, "The verification link is invalid or has expired.", null);
        }

        var now = DateTime.UtcNow;
        if (stored.ConsumedAt.HasValue || stored.RevokedAt.HasValue)
        {
            return (false, "The verification link has already been used.", stored.UserId);
        }

        if (stored.ExpiresAt <= now)
        {
            stored.RevokedAt = now;
            await _dbContext.SaveChangesAsync();
            return (false, "The verification link has expired.", stored.UserId);
        }

        var user = stored.User;
        if (user == null)
        {
            return (false, "The account no longer exists.", stored.UserId);
        }

        if (!user.EmailConfirmed)
        {
            user.EmailConfirmed = true;
            user.EmailConfirmedAt = now;
        }

        stored.ConsumedAt = now;
        await RevokeOtherTokensAsync(user.Id, UserTokenTypes.EmailVerification, stored.Id, now);
        await _dbContext.SaveChangesAsync();

        return (true, null, user.Id);
    }

    public async Task<bool> ResendVerification(string email)
    {
        var normalizedEmail = SecurityTokenGenerator.NormalizeEmail(email);
        if (normalizedEmail == null)
        {
            return false;
        }

        var user = await _dbContext.Users.FirstOrDefaultAsync(u =>
            u.Email != null && u.Email.ToLower() == normalizedEmail && !u.EmailConfirmed);

        if (user == null)
        {
            // Generic response: never reveal whether the address exists.
            return false;
        }

        await SendVerificationEmailAsync(user, null);
        return true;
    }

    public async Task<bool> ForgotPassword(string email)
    {
        var normalizedEmail = SecurityTokenGenerator.NormalizeEmail(email);
        if (normalizedEmail == null)
        {
            return false;
        }

        var user = await _dbContext.Users.FirstOrDefaultAsync(u =>
            u.Email != null && u.Email.ToLower() == normalizedEmail);

        if (user == null || string.IsNullOrWhiteSpace(user.Email))
        {
            // Generic response: never reveal whether the address exists.
            return false;
        }

        var (_, rawToken) = await CreateTokenAsync(
            user,
            UserTokenTypes.PasswordReset,
            GetPasswordResetLifetime(),
            null);

        var result = await _accountEmailService.SendPasswordResetAsync(user, rawToken);
        if (!result.Success)
        {
            _logger.LogWarning(
                "The password reset email could not be sent to user {UserId}: {Error}",
                user.Id,
                result.Error);
        }

        return true;
    }

    public async Task<(bool Success, string? Error)> ResetPasswordWithToken(
        string token,
        string newPassword)
    {
        if (!ValidatePassword(newPassword))
        {
            return (false, "Password must be 8-100 characters and contain at least one letter and one digit.");
        }

        if (string.IsNullOrWhiteSpace(token))
        {
            return (false, "The reset link is invalid or has expired.");
        }

        var hash = SecurityTokenGenerator.HashToken(token);
        var stored = await _dbContext.UserTokens
            .Include(t => t.User)
            .FirstOrDefaultAsync(t => t.TokenHash == hash && t.Type == UserTokenTypes.PasswordReset);

        if (stored == null)
        {
            return (false, "The reset link is invalid or has expired.");
        }

        var now = DateTime.UtcNow;
        if (stored.ConsumedAt.HasValue || stored.RevokedAt.HasValue)
        {
            return (false, "The reset link has already been used.");
        }

        if (stored.ExpiresAt <= now)
        {
            stored.RevokedAt = now;
            await _dbContext.SaveChangesAsync();
            return (false, "The reset link has expired.");
        }

        var user = stored.User;
        if (user == null)
        {
            return (false, "The account no longer exists.");
        }

        user.PasswordHash = HashPassword(newPassword);

        // Following the link proves ownership of the address, so an unverified
        // account is activated at the same time.
        if (!user.EmailConfirmed)
        {
            user.EmailConfirmed = true;
            user.EmailConfirmedAt = now;
        }

        stored.ConsumedAt = now;
        await RevokeOtherTokensAsync(user.Id, UserTokenTypes.PasswordReset, stored.Id, now);
        await _dbContext.SaveChangesAsync();

        await _authTokenService.RevokeAllAsync(user.Id);
        return (true, null);
    }

    public bool ValidateUsername(string username)
    {
        return !string.IsNullOrWhiteSpace(username)
            && username.Length >= 3
            && username.Length <= 50
            && username.All(c => char.IsLetterOrDigit(c) || c == '_' || c == '-');
    }

    public bool ValidatePassword(string password)
    {
        return !string.IsNullOrWhiteSpace(password)
            && password.Length >= 8
            && password.Length <= 100
            && password.Any(char.IsLetter)
            && password.Any(char.IsDigit);
    }

    private async Task SendVerificationEmailAsync(User user, string? createdByIp)
    {
        var (_, rawToken) = await CreateTokenAsync(
            user,
            UserTokenTypes.EmailVerification,
            GetEmailVerificationLifetime(),
            createdByIp);

        var result = await _accountEmailService.SendEmailVerificationAsync(user, rawToken);
        if (!result.Success)
        {
            _logger.LogWarning(
                "The verification email could not be sent to user {UserId}: {Error}",
                user.Id,
                result.Error);
        }
    }

    private async Task<(UserToken Token, string RawToken)> CreateTokenAsync(
        User user,
        string type,
        TimeSpan lifetime,
        string? createdByIp)
    {
        var now = DateTime.UtcNow;

        var activeTokens = await _dbContext.UserTokens
            .Where(t => t.UserId == user.Id
                        && t.Type == type
                        && t.ConsumedAt == null
                        && t.RevokedAt == null)
            .ToListAsync();

        foreach (var activeToken in activeTokens)
        {
            activeToken.RevokedAt = now;
        }

        var rawToken = SecurityTokenGenerator.GenerateToken();
        var token = new UserToken
        {
            UserId = user.Id,
            Type = type,
            TokenHash = SecurityTokenGenerator.HashToken(rawToken),
            FamilyId = Guid.NewGuid().ToString("N"),
            ExpiresAt = now.Add(lifetime),
            CreatedAt = now,
            CreatedByIp = createdByIp
        };

        _dbContext.UserTokens.Add(token);
        await _dbContext.SaveChangesAsync();

        return (token, rawToken);
    }

    private async Task RevokeOtherTokensAsync(int userId, string type, int keepTokenId, DateTime now)
    {
        var otherTokens = await _dbContext.UserTokens
            .Where(t => t.UserId == userId
                        && t.Type == type
                        && t.Id != keepTokenId
                        && t.ConsumedAt == null
                        && t.RevokedAt == null)
            .ToListAsync();

        foreach (var otherToken in otherTokens)
        {
            otherToken.RevokedAt = now;
        }
    }

    private TimeSpan GetEmailVerificationLifetime()
    {
        return TimeSpan.FromHours(GetPositiveInt("Auth:EmailVerificationTokenHours", 24));
    }

    private TimeSpan GetPasswordResetLifetime()
    {
        return TimeSpan.FromMinutes(GetPositiveInt("Auth:PasswordResetTokenMinutes", 30));
    }

    private int GetPositiveInt(string key, int defaultValue)
    {
        var raw = _configuration[key];
        return int.TryParse(raw, out var value) && value > 0 ? value : defaultValue;
    }

    private static string HashPassword(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSizeBytes);
        var hash = Rfc2898DeriveBytes.Pbkdf2(
            password,
            salt,
            Pbkdf2Iterations,
            HashAlgorithmName.SHA256,
            HashSizeBytes);

        return $"{Pbkdf2Prefix}{Pbkdf2Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    private static bool IsPbkdf2Hash(string storedHash)
    {
        return storedHash.StartsWith(Pbkdf2Prefix, StringComparison.Ordinal);
    }

    private static bool VerifyPassword(string password, string storedHash)
    {
        if (string.IsNullOrEmpty(storedHash))
        {
            return false;
        }

        return IsPbkdf2Hash(storedHash)
            ? VerifyPbkdf2Password(password, storedHash)
            : VerifyLegacyHmacPassword(password, storedHash);
    }

    private static bool VerifyPbkdf2Password(string password, string storedHash)
    {
        try
        {
            var parts = storedHash.Split('$');
            if (parts.Length != 5
                || !int.TryParse(parts[2], out var iterations)
                || iterations < 1)
            {
                return false;
            }

            var salt = Convert.FromBase64String(parts[3]);
            var expectedHash = Convert.FromBase64String(parts[4]);
            var computedHash = Rfc2898DeriveBytes.Pbkdf2(
                password,
                salt,
                iterations,
                HashAlgorithmName.SHA256,
                expectedHash.Length);

            return CryptographicOperations.FixedTimeEquals(computedHash, expectedHash);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>
    /// Verifies hashes produced by the previous HMAC-SHA256 implementation so that
    /// existing accounts can still sign in and be upgraded to PBKDF2 on success.
    /// </summary>
    private static bool VerifyLegacyHmacPassword(string password, string storedHash)
    {
        var parts = storedHash.Split(':');
        if (parts.Length != 2)
        {
            return false;
        }

        try
        {
            var key = Convert.FromBase64String(parts[0]);
            var hash = Convert.FromBase64String(parts[1]);

            using var hmac = new HMACSHA256(key);
            var computedHash = hmac.ComputeHash(Encoding.UTF8.GetBytes(password));
            return CryptographicOperations.FixedTimeEquals(computedHash, hash);
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
