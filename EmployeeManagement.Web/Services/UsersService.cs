using System.Net.Http.Json;
using System.Text.Json;
using EmployeeManagement.Models;

namespace EmployeeManagement.Web.Services;

public class UsersService : IUsersService
{
    private readonly HttpClient _httpClient;

    public UsersService(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<List<UserSummary>> GetUsersAsync()
    {
        try
        {
            var response = await _httpClient.GetAsync("api/v1/users");
            await HttpServiceHelper.EnsureSuccessOrThrowAsync(response, "load users");
            var users = await response.Content.ReadFromJsonAsync<List<UserSummary>>();
            return users ?? new List<UserSummary>();
        }
        catch (Exception ex) when (ex is not HttpRequestException)
        {
            throw HttpServiceHelper.TranslateNetworkException(ex, "load users");
        }
    }

    public async Task<(bool Success, string? Error)> CreateUserAsync(string username, string password, string role)
    {
        try
        {
            var response = await _httpClient.PostAsJsonAsync("api/v1/users", new
            {
                Username = username,
                Password = password,
                Role = role
            });

            return response.IsSuccessStatusCode
                ? (true, null)
                : (false, await ReadErrorAsync(response));
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public async Task<(bool Success, string? Error)> UpdateRoleAsync(int userId, string role)
    {
        try
        {
            var response = await _httpClient.PutAsJsonAsync($"api/v1/users/{userId}/role", new { Role = role });
            return response.IsSuccessStatusCode
                ? (true, null)
                : (false, await ReadErrorAsync(response));
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public async Task<(bool Success, string? Error)> ResetPasswordAsync(int userId, string newPassword)
    {
        try
        {
            var response = await _httpClient.PostAsJsonAsync($"api/v1/users/{userId}/reset-password", new
            {
                NewPassword = newPassword
            });

            return response.IsSuccessStatusCode
                ? (true, null)
                : (false, await ReadErrorAsync(response));
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public async Task<(bool Success, string? Error)> DeleteUserAsync(int userId)
    {
        try
        {
            var response = await _httpClient.DeleteAsync($"api/v1/users/{userId}");
            return response.IsSuccessStatusCode
                ? (true, null)
                : (false, await ReadErrorAsync(response));
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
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
}
