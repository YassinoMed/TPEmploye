using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EmployeeManagement.Api.Data;
using EmployeeManagement.Models;
using Microsoft.Extensions.DependencyInjection;

namespace EmployeeManagement.Tests;

/// <summary>
/// Regression tests for the five features that used to be out of scope (§3.3bis):
/// email verification at signup (#17), password reset by email link (#19),
/// thumbnails for the seeded SVG photos (#21), login auditing with retention (#13)
/// and rotating/revocable JWTs (#5).
/// </summary>
public class SecurityFeaturesTests : IClassFixture<CustomApiFactory>
{
    private readonly CustomApiFactory _factory;
    private readonly HttpClient _anonymousClient;

    public SecurityFeaturesTests(CustomApiFactory factory)
    {
        _factory = factory;
        _anonymousClient = factory.CreateClient();
    }

    private sealed record TokenPair(
        string Token,
        string RefreshToken,
        DateTime AccessTokenExpiresAt,
        DateTime RefreshTokenExpiresAt,
        string Role,
        string Username,
        string Message);

    private static string NewSuffix() => Guid.NewGuid().ToString("N")[..10];

    private async Task<TokenPair> LoginAsync(string username, string password)
    {
        var response = await _anonymousClient.PostAsJsonAsync("/api/auth/login", new
        {
            Username = username,
            Password = password
        });
        response.EnsureSuccessStatusCode();

        var pair = await response.Content.ReadFromJsonAsync<TokenPair>();
        Assert.NotNull(pair);
        Assert.False(string.IsNullOrWhiteSpace(pair!.Token));
        Assert.False(string.IsNullOrWhiteSpace(pair.RefreshToken));
        return pair;
    }

    private async Task<string> AdminTokenAsync()
    {
        var pair = await LoginAsync("admin", "Admin123!");
        return pair.Token;
    }

    private HttpClient AuthenticatedClient(string token)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private async Task<(string Username, string Email, string Password, string Token)> CreateVerifiedUserAsync()
    {
        var suffix = NewSuffix();
        var username = $"user_{suffix}";
        var email = $"{username}@example.com";
        const string password = "Password123!";

        var registerResponse = await _anonymousClient.PostAsJsonAsync("/api/auth/register", new
        {
            Username = username,
            Email = email,
            Password = password
        });
        Assert.Equal(HttpStatusCode.OK, registerResponse.StatusCode);

        var verificationEmail = _factory.FindLatestEmailTo(email);
        Assert.NotNull(verificationEmail);
        var verificationToken = CustomApiFactory.ExtractToken(verificationEmail);
        Assert.False(string.IsNullOrWhiteSpace(verificationToken));

        var verifyResponse = await _anonymousClient.PostAsJsonAsync("/api/auth/verify-email", new
        {
            Token = verificationToken
        });
        Assert.Equal(HttpStatusCode.OK, verifyResponse.StatusCode);

        var pair = await LoginAsync(username, password);
        return (username, email, password, pair.Token);
    }

    private static JsonElement DecodeJwtPayload(string token)
    {
        var parts = token.Split('.');
        Assert.Equal(3, parts.Length);

        var base64 = parts[1].Replace('-', '+').Replace('_', '/');
        switch (base64.Length % 4)
        {
            case 2: base64 += "=="; break;
            case 3: base64 += "="; break;
        }

        return JsonDocument.Parse(Convert.FromBase64String(base64)).RootElement;
    }

    private static string? FindRepositoryFile(string relativePath)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        for (var i = 0; i < 10 && directory != null; i++, directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, relativePath);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    // ------------------------------------------------------------------
    // #17 — Vérification de l'adresse e-mail à l'inscription.
    // ------------------------------------------------------------------

    [Fact]
    public async Task EmailVerification_RegistrationRequiresConfirmationBeforeLogin()
    {
        var suffix = NewSuffix();
        var username = $"verify_{suffix}";
        var email = $"{username}@example.com";
        const string password = "Password123!";

        var registerResponse = await _anonymousClient.PostAsJsonAsync("/api/auth/register", new
        {
            Username = username,
            Email = email,
            Password = password
        });

        Assert.Equal(HttpStatusCode.OK, registerResponse.StatusCode);
        var registerBody = await registerResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(registerBody.GetProperty("emailVerificationRequired").GetBoolean());

        // The verification message was written to the file outbox, not sent over SMTP.
        var emailContent = _factory.FindLatestEmailTo(email);
        Assert.NotNull(emailContent);
        Assert.Contains("Verify your EmployeeManagement email address", emailContent);

        var token = CustomApiFactory.ExtractToken(emailContent);
        Assert.False(string.IsNullOrWhiteSpace(token));

        // Sign-in is refused until the address is confirmed.
        var blockedLogin = await _anonymousClient.PostAsJsonAsync("/api/auth/login", new
        {
            Username = username,
            Password = password
        });

        Assert.Equal(HttpStatusCode.Unauthorized, blockedLogin.StatusCode);
        var blockedBody = await blockedLogin.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(blockedBody.GetProperty("emailNotVerified").GetBoolean());

        var verifyResponse = await _anonymousClient.PostAsJsonAsync("/api/auth/verify-email", new
        {
            Token = token
        });
        Assert.Equal(HttpStatusCode.OK, verifyResponse.StatusCode);

        var loginResponse = await _anonymousClient.PostAsJsonAsync("/api/auth/login", new
        {
            Username = username,
            Password = password
        });
        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);

        // A verification token is single use.
        var replayResponse = await _anonymousClient.PostAsJsonAsync("/api/auth/verify-email", new
        {
            Token = token
        });
        Assert.Equal(HttpStatusCode.BadRequest, replayResponse.StatusCode);
    }

    [Fact]
    public async Task Registration_WithoutEmail_RemainsActiveImmediately()
    {
        var username = $"legacy_{NewSuffix()}";

        var registerResponse = await _anonymousClient.PostAsJsonAsync("/api/auth/register", new
        {
            Username = username,
            Password = "Password123!"
        });

        Assert.Equal(HttpStatusCode.OK, registerResponse.StatusCode);
        var body = await registerResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(body.GetProperty("emailVerificationRequired").GetBoolean());

        var loginResponse = await _anonymousClient.PostAsJsonAsync("/api/auth/login", new
        {
            Username = username,
            Password = "Password123!"
        });
        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);
    }

    // ------------------------------------------------------------------
    // #19 — Réinitialisation du mot de passe par lien e-mail.
    // ------------------------------------------------------------------

    [Fact]
    public async Task PasswordReset_EmailLinkChangesPasswordAndIsSingleUse()
    {
        var (username, email, oldPassword, _) = await CreateVerifiedUserAsync();

        var forgotResponse = await _anonymousClient.PostAsJsonAsync("/api/auth/forgot-password", new
        {
            Email = email
        });
        Assert.Equal(HttpStatusCode.OK, forgotResponse.StatusCode);

        var resetEmail = _factory.FindLatestEmailTo(email);
        Assert.NotNull(resetEmail);
        Assert.Contains("Reset your EmployeeManagement password", resetEmail);

        var resetToken = CustomApiFactory.ExtractToken(resetEmail);
        Assert.False(string.IsNullOrWhiteSpace(resetToken));

        const string newPassword = "BrandNewPassword456!";
        var resetResponse = await _anonymousClient.PostAsJsonAsync("/api/auth/reset-password", new
        {
            Token = resetToken,
            NewPassword = newPassword
        });
        Assert.Equal(HttpStatusCode.OK, resetResponse.StatusCode);

        var oldPasswordLogin = await _anonymousClient.PostAsJsonAsync("/api/auth/login", new
        {
            Username = username,
            Password = oldPassword
        });
        Assert.Equal(HttpStatusCode.Unauthorized, oldPasswordLogin.StatusCode);

        var newPasswordLogin = await _anonymousClient.PostAsJsonAsync("/api/auth/login", new
        {
            Username = username,
            Password = newPassword
        });
        Assert.Equal(HttpStatusCode.OK, newPasswordLogin.StatusCode);

        var replayResponse = await _anonymousClient.PostAsJsonAsync("/api/auth/reset-password", new
        {
            Token = resetToken,
            NewPassword = "AnotherPassword789!"
        });
        Assert.Equal(HttpStatusCode.BadRequest, replayResponse.StatusCode);
    }

    [Fact]
    public async Task ForgotPassword_UnknownAddress_ReturnsGenericResponse()
    {
        var response = await _anonymousClient.PostAsJsonAsync("/api/auth/forgot-password", new
        {
            Email = $"unknown_{NewSuffix()}@example.com"
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains(
            "If an account matches this address",
            body.GetProperty("message").GetString());
    }

    // ------------------------------------------------------------------
    // #21 — Vignettes des photos SVG de démonstration.
    // ------------------------------------------------------------------

    [Fact]
    public async Task SeededSvgEmployees_ExposeCommittedThumbnails()
    {
        var adminClient = AuthenticatedClient(await AdminTokenAsync());

        var response = await adminClient.GetAsync("/api/employees");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var paged = await response.Content.ReadFromJsonAsync<PagedResult<Employee>>();
        Assert.NotNull(paged);

        var seeded = paged!.Items
            .Where(e => e.PhotoPath.EndsWith(".svg", StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.Equal(4, seeded.Count);

        foreach (var employee in seeded)
        {
            Assert.False(string.IsNullOrWhiteSpace(employee.PhotoThumbnailPath));
            Assert.EndsWith("_thumb.png", employee.PhotoThumbnailPath);

            var file = FindRepositoryFile(
                Path.Combine("EmployeeManagement.Web", "wwwroot", employee.PhotoThumbnailPath!));
            Assert.NotNull(file);
        }
    }

    // ------------------------------------------------------------------
    // #13 — Audit des connexions et rétention des journaux.
    // ------------------------------------------------------------------

    [Fact]
    public async Task AuthenticationEvents_AreAuditedAndExpiredEntriesArePurged()
    {
        var adminToken = await AdminTokenAsync();
        var adminClient = AuthenticatedClient(adminToken);

        var authLogs = await adminClient.GetFromJsonAsync<AuditLog[]>("/api/audit?entityType=Auth&limit=200");
        Assert.NotNull(authLogs);
        Assert.Contains(authLogs!, log => log.Action == "LoginSucceeded");

        var retention = await adminClient.GetFromJsonAsync<AuditRetentionInfo>("/api/audit/retention");
        Assert.NotNull(retention);
        Assert.True(retention!.RetentionDays > 0);
        Assert.True(retention.TotalEntries > 0);

        // Insert an entry that is already past the retention window.
        int expiredId;
        using (var scope = _factory.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var expired = new AuditLog
            {
                EntityType = "Employee",
                EntityId = 0,
                Action = "Purged",
                Details = "expired test entry",
                CreatedBy = "tests",
                CreatedAt = DateTime.UtcNow.AddDays(-(retention.RetentionDays + 30))
            };

            dbContext.AuditLogs.Add(expired);
            await dbContext.SaveChangesAsync();
            expiredId = expired.Id;
        }

        var purgeResponse = await adminClient.PostAsync("/api/audit/retention/purge", null);
        Assert.Equal(HttpStatusCode.OK, purgeResponse.StatusCode);

        var purgeBody = await purgeResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(purgeBody.GetProperty("removed").GetInt32() >= 1);

        var remaining = await adminClient.GetFromJsonAsync<AuditLog[]>("/api/audit?limit=500");
        Assert.DoesNotContain(remaining!, log => log.Id == expiredId);
    }

    // ------------------------------------------------------------------
    // #5 — Rotation et révocation des JWT.
    // ------------------------------------------------------------------

    [Fact]
    public async Task RefreshToken_RotatesAndReuseRevokesTheWholeSession()
    {
        var pair = await LoginAsync("admin", "Admin123!");

        // The access token is short lived (15 minutes by default).
        var payload = DecodeJwtPayload(pair.Token);
        var lifetimeMinutes = (payload.GetProperty("exp").GetInt64()
                               - payload.GetProperty("iat").GetInt64()) / 60;
        Assert.InRange(lifetimeMinutes, 10, 20);

        // The refresh token lives much longer.
        Assert.True(pair.RefreshTokenExpiresAt > pair.AccessTokenExpiresAt);

        var firstRefresh = await _anonymousClient.PostAsJsonAsync("/api/auth/refresh", new
        {
            RefreshToken = pair.RefreshToken
        });
        Assert.Equal(HttpStatusCode.OK, firstRefresh.StatusCode);

        var rotated = await firstRefresh.Content.ReadFromJsonAsync<TokenPair>();
        Assert.NotNull(rotated);
        Assert.NotEqual(pair.RefreshToken, rotated!.RefreshToken);
        Assert.NotEqual(pair.Token, rotated.Token);

        var rotatedClient = AuthenticatedClient(rotated.Token);
        var authorizedResponse = await rotatedClient.GetAsync("/api/departments");
        Assert.Equal(HttpStatusCode.OK, authorizedResponse.StatusCode);

        // Presenting the already-rotated token is treated as theft.
        var reuseResponse = await _anonymousClient.PostAsJsonAsync("/api/auth/refresh", new
        {
            RefreshToken = pair.RefreshToken
        });
        Assert.Equal(HttpStatusCode.Unauthorized, reuseResponse.StatusCode);

        // The whole family is revoked, including the token issued by the rotation.
        var familyResponse = await _anonymousClient.PostAsJsonAsync("/api/auth/refresh", new
        {
            RefreshToken = rotated.RefreshToken
        });
        Assert.Equal(HttpStatusCode.Unauthorized, familyResponse.StatusCode);

        // Access tokens issued before the reuse detection are invalidated too.
        var revokedAccessResponse = await rotatedClient.GetAsync("/api/departments");
        Assert.Equal(HttpStatusCode.Unauthorized, revokedAccessResponse.StatusCode);
    }

    [Fact]
    public async Task Logout_BlacklistsTheAccessTokenAndRevokesTheRefreshToken()
    {
        var pair = await LoginAsync("admin", "Admin123!");
        var client = AuthenticatedClient(pair.Token);

        var logoutResponse = await client.PostAsJsonAsync("/api/auth/logout", new
        {
            RefreshToken = pair.RefreshToken
        });
        Assert.Equal(HttpStatusCode.OK, logoutResponse.StatusCode);

        var reusedAccessResponse = await client.GetAsync("/api/departments");
        Assert.Equal(HttpStatusCode.Unauthorized, reusedAccessResponse.StatusCode);

        var refreshResponse = await _anonymousClient.PostAsJsonAsync("/api/auth/refresh", new
        {
            RefreshToken = pair.RefreshToken
        });
        Assert.Equal(HttpStatusCode.Unauthorized, refreshResponse.StatusCode);
    }

    [Fact]
    public async Task ChangePassword_ReissuesTokensAndRevokesOtherSessions()
    {
        var adminClient = AuthenticatedClient(await AdminTokenAsync());
        var suffix = NewSuffix();
        var username = $"change_{suffix}";

        var createResponse = await adminClient.PostAsJsonAsync("/api/users", new
        {
            Username = username,
            Email = $"{username}@example.com",
            Password = "Password123!",
            Role = "User"
        });
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);

        var created = await createResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(created.GetProperty("emailConfirmed").GetBoolean());

        var firstSession = await LoginAsync(username, "Password123!");
        var secondSession = await LoginAsync(username, "Password123!");

        var changeClient = AuthenticatedClient(firstSession.Token);
        var changeResponse = await changeClient.PostAsJsonAsync("/api/auth/change-password", new
        {
            CurrentPassword = "Password123!",
            NewPassword = "ChangedPassword456!"
        });
        Assert.Equal(HttpStatusCode.OK, changeResponse.StatusCode);

        var reissued = await changeResponse.Content.ReadFromJsonAsync<TokenPair>();
        Assert.NotNull(reissued);
        Assert.False(string.IsNullOrWhiteSpace(reissued!.Token));

        // The token that performed the change is blacklisted.
        var oldAccessResponse = await changeClient.GetAsync("/api/departments");
        Assert.Equal(HttpStatusCode.Unauthorized, oldAccessResponse.StatusCode);

        // Every other session is revoked.
        var otherRefreshResponse = await _anonymousClient.PostAsJsonAsync("/api/auth/refresh", new
        {
            RefreshToken = secondSession.RefreshToken
        });
        Assert.Equal(HttpStatusCode.Unauthorized, otherRefreshResponse.StatusCode);

        var oldPasswordLogin = await _anonymousClient.PostAsJsonAsync("/api/auth/login", new
        {
            Username = username,
            Password = "Password123!"
        });
        Assert.Equal(HttpStatusCode.Unauthorized, oldPasswordLogin.StatusCode);

        var newPasswordLogin = await _anonymousClient.PostAsJsonAsync("/api/auth/login", new
        {
            Username = username,
            Password = "ChangedPassword456!"
        });
        Assert.Equal(HttpStatusCode.OK, newPasswordLogin.StatusCode);
    }
}
