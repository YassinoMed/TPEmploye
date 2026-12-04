using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.JSInterop;
using EmployeeManagement.Web.Models;

namespace EmployeeManagement.Web.Services;

public class AuthService : IAuthService
{
    private const string TokenKey = "auth_token";
    private const string RefreshTokenKey = "auth_refresh_token";
    private const string AccessTokenExpiresAtKey = "auth_token_expires_at";
    private const string RefreshTokenExpiresAtKey = "auth_refresh_token_expires_at";
    private const string UsernameKey = "auth_username";
    private const string RoleKey = "auth_role";

    // Access tokens are renewed 30 seconds before they expire so a request
    // never leaves with a token that dies in flight.
    private static readonly TimeSpan RefreshSkew = TimeSpan.FromSeconds(30);

    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IJSRuntime _jsRuntime;
    private readonly string _apiBaseUrl;

    public AuthService(IHttpClientFactory httpClientFactory, IJSRuntime jsRuntime, IConfiguration configuration)
    {
        _httpClientFactory = httpClientFactory;
        _jsRuntime = jsRuntime;
        _apiBaseUrl = configuration["ApiBaseUrl"] ?? "http://localhost:5280/";
    }

    public async Task<bool> IsAuthenticated()
    {
        var token = await GetTokenAsync();
        return !string.IsNullOrWhiteSpace(token);
    }

    public async Task<string?> GetTokenAsync()
    {
        return await _jsRuntime.InvokeAsync<string?>("localStorage.getItem", TokenKey);
    }

    public async Task<string?> GetValidTokenAsync()
    {
        var token = await GetTokenAsync();
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        var expiresAt = await GetStoredAccessTokenExpiryAsync()
                        ?? TryReadJwtExpiry(token);

        if (!expiresAt.HasValue || expiresAt.Value > DateTime.UtcNow.Add(RefreshSkew))
        {
            return token;
        }

        if (await TryRefreshTokenAsync())
        {
            return await GetTokenAsync();
        }

        return expiresAt.Value <= DateTime.UtcNow ? null : token;
    }

    public async Task<LoginResult> LoginAsync(string username, string password)
    {
        try
        {
            // Use the "api" client which does NOT have the auth header handler attached.
            var client = _httpClientFactory.CreateClient("api");

            var response = await client.PostAsJsonAsync($"{_apiBaseUrl}api/auth/login", new
            {
                Username = username,
                Password = password
            });

            if (!response.IsSuccessStatusCode)
            {
                var (error, emailNotVerified) = await ReadLoginErrorAsync(response);
                return new LoginResult
                {
                    Success = false,
                    EmailNotVerified = emailNotVerified,
                    Error = error
                };
            }

            var result = await response.Content.ReadFromJsonAsync<LoginResponse>();
            if (result == null || string.IsNullOrWhiteSpace(result.Token))
            {
                return new LoginResult
                {
                    Success = false,
                    Error = "The server returned an empty authentication response."
                };
            }

            await StoreSessionAsync(result);

            return new LoginResult
            {
                Success = true,
                Response = result
            };
        }
        catch (Exception ex)
        {
            return new LoginResult { Success = false, Error = ex.Message };
        }
    }

    public async Task<bool> TryRefreshTokenAsync(string? staleAccessToken = null)
    {
        await _refreshLock.WaitAsync();
        try
        {
            // Another request may already have rotated the session while this
            // caller was waiting for the lock.
            var currentToken = await GetTokenAsync();
            if (!string.IsNullOrWhiteSpace(staleAccessToken)
                && !string.IsNullOrWhiteSpace(currentToken)
                && !string.Equals(currentToken, staleAccessToken, StringComparison.Ordinal))
            {
                return true;
            }

            var refreshToken = await GetRefreshTokenAsync();
            if (string.IsNullOrWhiteSpace(refreshToken))
            {
                return false;
            }

            var client = _httpClientFactory.CreateClient("api");
            var response = await client.PostAsJsonAsync($"{_apiBaseUrl}api/auth/refresh", new
            {
                RefreshToken = refreshToken
            });

            if (!response.IsSuccessStatusCode)
            {
                // The refresh token is expired, revoked or reused: the session is dead.
                await ClearSessionAsync();
                return false;
            }

            var pair = await response.Content.ReadFromJsonAsync<TokenPairResponse>();
            if (pair == null || string.IsNullOrWhiteSpace(pair.Token))
            {
                await ClearSessionAsync();
                return false;
            }

            await StoreTokensAsync(
                pair.Token,
                pair.RefreshToken,
                pair.AccessTokenExpiresAt,
                pair.RefreshTokenExpiresAt);

            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    public async Task LogoutAsync()
    {
        var accessToken = await GetTokenAsync();
        var refreshToken = await GetRefreshTokenAsync();

        await ClearSessionAsync();

        // Best effort: revoke the refresh token and blacklist the access token.
        // The local session is already cleared, so a slow API must not block the UI.
        try
        {
            var client = _httpClientFactory.CreateClient("api");
            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                $"{_apiBaseUrl}api/auth/logout")
            {
                Content = JsonContent.Create(new { RefreshToken = refreshToken })
            };

            if (!string.IsNullOrWhiteSpace(accessToken))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            }

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            await client.SendAsync(request, timeout.Token);
        }
        catch
        {
            // Signing out locally is enough when the API is unreachable.
        }
    }

    public async Task<RegistrationResult> RegisterAsync(string username, string email, string password)
    {
        try
        {
            // The "api" client intentionally has no bearer token attached:
            // registration must work for anonymous visitors.
            var client = _httpClientFactory.CreateClient("api");

            var response = await client.PostAsJsonAsync($"{_apiBaseUrl}api/auth/register", new
            {
                Username = username,
                Email = email,
                Password = password
            });

            if (response.IsSuccessStatusCode)
            {
                RegisterResponse? body = null;
                try
                {
                    body = await response.Content.ReadFromJsonAsync<RegisterResponse>();
                }
                catch
                {
                    // An empty/invalid body is not fatal: the account was created.
                }

                return new RegistrationResult
                {
                    Success = true,
                    EmailVerificationRequired = body?.EmailVerificationRequired ?? false,
                    Message = body?.Message
                };
            }

            var detail = await ReadErrorAsync(response);
            return new RegistrationResult { Success = false, Error = detail };
        }
        catch (Exception ex)
        {
            return new RegistrationResult { Success = false, Error = ex.Message };
        }
    }

    public async Task<(bool Success, string? Error)> VerifyEmailAsync(string token)
    {
        return await PostAsync(
            "api/auth/verify-email",
            new { Token = token },
            "The verification link is invalid or has expired.");
    }

    public async Task<(bool Success, string? Error)> ResendVerificationAsync(string email)
    {
        return await PostAsync(
            "api/auth/resend-verification",
            new { Email = email },
            "The verification email could not be requested.");
    }

    public async Task<(bool Success, string? Error)> ForgotPasswordAsync(string email)
    {
        return await PostAsync(
            "api/auth/forgot-password",
            new { Email = email },
            "The password reset request failed.");
    }

    public async Task<(bool Success, string? Error)> ResetPasswordAsync(string token, string newPassword)
    {
        return await PostAsync(
            "api/auth/reset-password",
            new { Token = token, NewPassword = newPassword },
            "The reset link is invalid or has expired.");
    }

    public async Task<(bool Success, string? Error)> ChangePasswordAsync(string currentPassword, string newPassword)
    {
        try
        {
            var client = _httpClientFactory.CreateClient("api");

            var token = await GetTokenAsync();
            if (string.IsNullOrWhiteSpace(token))
            {
                return (false, "You must be signed in to change your password.");
            }

            var request = new HttpRequestMessage(
                HttpMethod.Post,
                $"{_apiBaseUrl}api/auth/change-password")
            {
                Content = JsonContent.Create(new { CurrentPassword = currentPassword, NewPassword = newPassword })
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

            var response = await client.SendAsync(request);

            if (response.IsSuccessStatusCode)
            {
                // A password change revokes every session. The API returns a
                // fresh pair so this browser stays signed in.
                TokenPairResponse? pair = null;
                try
                {
                    pair = await response.Content.ReadFromJsonAsync<TokenPairResponse>();
                }
                catch
                {
                    // Keep the current session if the body cannot be parsed.
                }

                if (pair != null && !string.IsNullOrWhiteSpace(pair.Token))
                {
                    await StoreTokensAsync(
                        pair.Token,
                        pair.RefreshToken,
                        pair.AccessTokenExpiresAt,
                        pair.RefreshTokenExpiresAt);
                }

                return (true, null);
            }

            var detail = await ReadErrorAsync(response);
            return (false, detail);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public async Task<string?> GetUsernameAsync()
    {
        return await _jsRuntime.InvokeAsync<string?>("localStorage.getItem", UsernameKey);
    }

    public async Task<string?> GetRoleAsync()
    {
        return await _jsRuntime.InvokeAsync<string?>("localStorage.getItem", RoleKey);
    }

    private async Task<string?> GetRefreshTokenAsync()
    {
        return await _jsRuntime.InvokeAsync<string?>("localStorage.getItem", RefreshTokenKey);
    }

    private async Task<(bool Success, string? Error)> PostAsync(
        string relativeUrl,
        object payload,
        string fallbackError)
    {
        try
        {
            var client = _httpClientFactory.CreateClient("api");
            var response = await client.PostAsJsonAsync($"{_apiBaseUrl}{relativeUrl}", payload);

            if (response.IsSuccessStatusCode)
            {
                return (true, null);
            }

            var detail = await ReadErrorAsync(response);
            return (false, string.IsNullOrWhiteSpace(detail) ? fallbackError : detail);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private async Task StoreSessionAsync(LoginResponse response)
    {
        await _jsRuntime.InvokeVoidAsync("localStorage.setItem", TokenKey, response.Token);
        await _jsRuntime.InvokeVoidAsync("localStorage.setItem", UsernameKey, response.Username);
        await _jsRuntime.InvokeVoidAsync("localStorage.setItem", RoleKey, response.Role);

        await StoreTokensAsync(
            response.Token,
            response.RefreshToken,
            response.AccessTokenExpiresAt,
            response.RefreshTokenExpiresAt);
    }

    private async Task StoreTokensAsync(
        string accessToken,
        string? refreshToken,
        DateTime? accessTokenExpiresAt,
        DateTime? refreshTokenExpiresAt)
    {
        await _jsRuntime.InvokeVoidAsync("localStorage.setItem", TokenKey, accessToken);

        if (!string.IsNullOrWhiteSpace(refreshToken))
        {
            await _jsRuntime.InvokeVoidAsync("localStorage.setItem", RefreshTokenKey, refreshToken);
        }
        else
        {
            await _jsRuntime.InvokeVoidAsync("localStorage.removeItem", RefreshTokenKey);
        }

        await StoreDateAsync(AccessTokenExpiresAtKey, accessTokenExpiresAt);
        await StoreDateAsync(RefreshTokenExpiresAtKey, refreshTokenExpiresAt);
    }

    private async Task StoreDateAsync(string key, DateTime? value)
    {
        if (value.HasValue)
        {
            var utc = value.Value.Kind == DateTimeKind.Utc
                ? value.Value
                : value.Value.ToUniversalTime();
            await _jsRuntime.InvokeVoidAsync(
                "localStorage.setItem",
                key,
                utc.ToString("O", CultureInfo.InvariantCulture));
        }
        else
        {
            await _jsRuntime.InvokeVoidAsync("localStorage.removeItem", key);
        }
    }

    private async Task<DateTime?> GetStoredAccessTokenExpiryAsync()
    {
        var raw = await _jsRuntime.InvokeAsync<string?>("localStorage.getItem", AccessTokenExpiresAtKey);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        return DateTime.TryParse(
            raw,
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind,
            out var parsed)
            ? parsed.ToUniversalTime()
            : null;
    }

    private static DateTime? TryReadJwtExpiry(string token)
    {
        try
        {
            var parts = token.Split('.');
            if (parts.Length < 2)
            {
                return null;
            }

            var payloadBase64 = parts[1];
            var padded = payloadBase64.PadRight(
                payloadBase64.Length + (4 - payloadBase64.Length % 4) % 4,
                '=');
            var base64 = padded.Replace('-', '+').Replace('_', '/');
            var bytes = Convert.FromBase64String(base64);
            using var document = JsonDocument.Parse(bytes);

            if (document.RootElement.TryGetProperty("exp", out var exp)
                && exp.ValueKind == JsonValueKind.Number
                && exp.TryGetInt64(out var seconds))
            {
                return DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime;
            }
        }
        catch
        {
            // Invalid tokens are reported as unauthenticated by the API.
        }

        return null;
    }

    private async Task ClearSessionAsync()
    {
        await _jsRuntime.InvokeVoidAsync("localStorage.removeItem", TokenKey);
        await _jsRuntime.InvokeVoidAsync("localStorage.removeItem", RefreshTokenKey);
        await _jsRuntime.InvokeVoidAsync("localStorage.removeItem", AccessTokenExpiresAtKey);
        await _jsRuntime.InvokeVoidAsync("localStorage.removeItem", RefreshTokenExpiresAtKey);
        await _jsRuntime.InvokeVoidAsync("localStorage.removeItem", UsernameKey);
        await _jsRuntime.InvokeVoidAsync("localStorage.removeItem", RoleKey);
    }

    private static async Task<(string? Error, bool EmailNotVerified)> ReadLoginErrorAsync(
        HttpResponseMessage response)
    {
        try
        {
            var body = await response.Content.ReadAsStringAsync();
            if (string.IsNullOrWhiteSpace(body))
            {
                return ($"Login failed (HTTP {(int)response.StatusCode}).", false);
            }

            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;

            string? error = null;
            if (root.TryGetProperty("error", out var errorElement)
                && errorElement.ValueKind == JsonValueKind.String)
            {
                error = errorElement.GetString();
            }

            var emailNotVerified = false;
            if (root.TryGetProperty("emailNotVerified", out var verifiedElement)
                && verifiedElement.ValueKind is JsonValueKind.True or JsonValueKind.False)
            {
                emailNotVerified = verifiedElement.GetBoolean();
            }

            if (string.IsNullOrWhiteSpace(error))
            {
                error = $"Login failed (HTTP {(int)response.StatusCode}).";
            }

            return (error, emailNotVerified);
        }
        catch
        {
            return ($"Login failed (HTTP {(int)response.StatusCode}).", false);
        }
    }

    private static async Task<string> ReadErrorAsync(HttpResponseMessage response)
    {
        try
        {
            var body = await response.Content.ReadAsStringAsync();
            if (string.IsNullOrWhiteSpace(body))
            {
                return $"Request failed (HTTP {(int)response.StatusCode}).";
            }

            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var errorElement)
                && errorElement.ValueKind == JsonValueKind.String)
            {
                var error = errorElement.GetString();
                if (!string.IsNullOrWhiteSpace(error))
                {
                    return error;
                }
            }

            if (doc.RootElement.TryGetProperty("message", out var messageElement)
                && messageElement.ValueKind == JsonValueKind.String)
            {
                var message = messageElement.GetString();
                if (!string.IsNullOrWhiteSpace(message))
                {
                    return message;
                }
            }

            if (doc.RootElement.TryGetProperty("errors", out var errorsElement)
                && errorsElement.ValueKind == JsonValueKind.Object)
            {
                var messages = new List<string>();
                foreach (var property in errorsElement.EnumerateObject())
                {
                    if (property.Value.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in property.Value.EnumerateArray())
                        {
                            var message = item.GetString();
                            if (!string.IsNullOrWhiteSpace(message))
                            {
                                messages.Add(message);
                            }
                        }
                    }
                }

                if (messages.Count > 0)
                {
                    return string.Join(" ", messages);
                }
            }

            return body;
        }
        catch
        {
            return $"Request failed (HTTP {(int)response.StatusCode}).";
        }
    }

    private sealed record RegisterResponse(bool EmailVerificationRequired, string? Message);

    private sealed record TokenPairResponse(
        string Token,
        string? RefreshToken,
        DateTime? AccessTokenExpiresAt,
        DateTime? RefreshTokenExpiresAt);
}
