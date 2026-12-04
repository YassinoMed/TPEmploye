using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using EmployeeManagement.Models;

namespace EmployeeManagement.Web.Services;

public class EmployeeService : IEmployeeService
{
    private const string DefaultAvatar = "images/avatar-default.svg";
    private readonly HttpClient _httpClient;

    public EmployeeService(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<PagedResult<Employee>> GetEmployees(EmployeeQueryParameters parameters)
    {
        try
        {
            var query = new Dictionary<string, string?>
            {
                ["searchTerm"] = parameters.SearchTerm,
                ["departmentId"] = parameters.DepartmentId?.ToString(),
                ["sortBy"] = parameters.SortBy,
                ["sortDirection"] = parameters.SortDirection,
                ["pageNumber"] = parameters.PageNumber.ToString(),
                ["pageSize"] = parameters.PageSize.ToString()
            };

            var queryString = string.Join("&",
                query.Where(kv => kv.Value != null)
                     .Select(kv => $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value!)}"));

            var url = $"api/v1/employees?{queryString}";
            var response = await _httpClient.GetAsync(url);
            await HttpServiceHelper.EnsureSuccessOrThrowAsync(response, "load employees");
            var result = await response.Content.ReadFromJsonAsync<PagedResult<Employee>>();
            return result ?? new PagedResult<Employee>();
        }
        catch (Exception ex) when (ex is not HttpRequestException)
        {
            throw HttpServiceHelper.TranslateNetworkException(ex, "load employees");
        }
    }

    public async Task<bool> EmailExists(string email, int? excludingEmployeeId = null)
    {
        try
        {
            var query = new Dictionary<string, string?>
            {
                ["email"] = email,
                ["excludingEmployeeId"] = excludingEmployeeId?.ToString()
            };

            var queryString = string.Join("&",
                query.Where(kv => kv.Value != null)
                     .Select(kv => $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value!)}"));

            var response = await _httpClient.GetAsync($"api/v1/employees/email-exists?{queryString}");
            await HttpServiceHelper.EnsureSuccessOrThrowAsync(response, "check email uniqueness");
            return await response.Content.ReadFromJsonAsync<bool>();
        }
        catch (Exception ex) when (ex is not HttpRequestException)
        {
            throw HttpServiceHelper.TranslateNetworkException(ex, "check email uniqueness");
        }
    }

    public async Task<byte[]> ExportEmployeesAsync(
        string? searchTerm,
        int? departmentId,
        string? sortBy = null,
        string? sortDirection = null,
        string format = "csv")
    {
        try
        {
            var query = new Dictionary<string, string?>
            {
                ["searchTerm"] = searchTerm,
                ["departmentId"] = departmentId?.ToString(),
                ["sortBy"] = sortBy,
                ["sortDirection"] = sortDirection,
                ["format"] = format
            };

            var queryString = string.Join("&",
                query.Where(kv => kv.Value != null)
                     .Select(kv => $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value!)}"));

            var url = $"api/v1/employees/export?{queryString}";
            var response = await _httpClient.GetAsync(url);
            await HttpServiceHelper.EnsureSuccessOrThrowAsync(response, "export employees");

            return await response.Content.ReadAsByteArrayAsync();
        }
        catch (Exception ex) when (ex is not HttpRequestException)
        {
            throw HttpServiceHelper.TranslateNetworkException(ex, "export employees");
        }
    }

    public async Task<Employee?> GetEmployee(int id)
    {
        try
        {
            var response = await _httpClient.GetAsync($"api/v1/employees/{id}");
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            await HttpServiceHelper.EnsureSuccessOrThrowAsync(response, $"load employee #{id}");
            return await response.Content.ReadFromJsonAsync<Employee>();
        }
        catch (Exception ex) when (ex is not HttpRequestException)
        {
            throw HttpServiceHelper.TranslateNetworkException(ex, $"load employee #{id}");
        }
    }

    public async Task<Employee> CreateEmployee(Employee employee)
    {
        try
        {
            var response = await _httpClient.PostAsJsonAsync("api/v1/employees", employee);
            await HttpServiceHelper.EnsureSuccessOrThrowAsync(response, "create employee");
            var created = await response.Content.ReadFromJsonAsync<Employee>();
            return created ?? throw new HttpRequestException("API returned an empty response after creating employee.");
        }
        catch (Exception ex) when (ex is not HttpRequestException)
        {
            throw HttpServiceHelper.TranslateNetworkException(ex, "create employee");
        }
    }

    public async Task<Employee> UpdateEmployee(Employee employee)
    {
        try
        {
            var response = await _httpClient.PutAsJsonAsync($"api/v1/employees/{employee.EmployeeId}", employee);
            await HttpServiceHelper.EnsureSuccessOrThrowAsync(response, $"update employee #{employee.EmployeeId}");
            var updated = await response.Content.ReadFromJsonAsync<Employee>();
            return updated ?? throw new HttpRequestException("API returned an empty response after updating employee.");
        }
        catch (Exception ex) when (ex is not HttpRequestException)
        {
            throw HttpServiceHelper.TranslateNetworkException(ex, $"update employee #{employee.EmployeeId}");
        }
    }

    public async Task<Employee> UploadEmployeePhoto(int employeeId, byte[] fileBytes, string fileName, string contentType)
    {
        try
        {
            using var content = new MultipartFormDataContent();
            using var fileContent = new ByteArrayContent(fileBytes);
            fileContent.Headers.ContentType = MediaTypeHeaderValue.Parse(
                string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType);
            content.Add(fileContent, "file", fileName);

            var response = await _httpClient.PostAsync($"api/v1/employees/{employeeId}/photo", content);
            await HttpServiceHelper.EnsureSuccessOrThrowAsync(response, $"upload photo for employee #{employeeId}");
            var updated = await response.Content.ReadFromJsonAsync<Employee>();
            return updated ?? throw new HttpRequestException("API returned an empty response after uploading photo.");
        }
        catch (Exception ex) when (ex is not HttpRequestException)
        {
            throw HttpServiceHelper.TranslateNetworkException(ex, $"upload photo for employee #{employeeId}");
        }
    }

    public async Task<Employee> DeleteEmployeePhoto(int employeeId)
    {
        try
        {
            var response = await _httpClient.DeleteAsync($"api/v1/employees/{employeeId}/photo");
            await HttpServiceHelper.EnsureSuccessOrThrowAsync(response, $"remove photo for employee #{employeeId}");
            var updated = await response.Content.ReadFromJsonAsync<Employee>();
            return updated ?? throw new HttpRequestException("API returned an empty response after removing photo.");
        }
        catch (Exception ex) when (ex is not HttpRequestException)
        {
            throw HttpServiceHelper.TranslateNetworkException(ex, $"remove photo for employee #{employeeId}");
        }
    }

    public async Task DeleteEmployee(int id)
    {
        try
        {
            var response = await _httpClient.DeleteAsync($"api/v1/employees/{id}");
            await HttpServiceHelper.EnsureSuccessOrThrowAsync(response, $"delete employee #{id}");
        }
        catch (Exception ex) when (ex is not HttpRequestException)
        {
            throw HttpServiceHelper.TranslateNetworkException(ex, $"delete employee #{id}");
        }
    }

    public async Task<List<Employee>> GetDeletedEmployeesAsync()
    {
        try
        {
            var response = await _httpClient.GetAsync("api/v1/employees/trash");
            await HttpServiceHelper.EnsureSuccessOrThrowAsync(response, "load deleted employees");
            var employees = await response.Content.ReadFromJsonAsync<List<Employee>>();
            return employees ?? new List<Employee>();
        }
        catch (Exception ex) when (ex is not HttpRequestException)
        {
            throw HttpServiceHelper.TranslateNetworkException(ex, "load deleted employees");
        }
    }

    public async Task<Employee?> RestoreEmployeeAsync(int id)
    {
        try
        {
            var response = await _httpClient.PostAsync($"api/v1/employees/{id}/restore", null);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            await HttpServiceHelper.EnsureSuccessOrThrowAsync(response, $"restore employee #{id}");
            return await response.Content.ReadFromJsonAsync<Employee>();
        }
        catch (Exception ex) when (ex is not HttpRequestException)
        {
            throw HttpServiceHelper.TranslateNetworkException(ex, $"restore employee #{id}");
        }
    }

    public async Task PurgeEmployeeAsync(int id)
    {
        try
        {
            var response = await _httpClient.DeleteAsync($"api/v1/employees/{id}/purge");
            await HttpServiceHelper.EnsureSuccessOrThrowAsync(response, $"purge employee #{id}");
        }
        catch (Exception ex) when (ex is not HttpRequestException)
        {
            throw HttpServiceHelper.TranslateNetworkException(ex, $"purge employee #{id}");
        }
    }

    public async Task EmptyTrashAsync()
    {
        try
        {
            var response = await _httpClient.PostAsync("api/v1/employees/trash/empty", null);
            await HttpServiceHelper.EnsureSuccessOrThrowAsync(response, "empty the trash");
        }
        catch (Exception ex) when (ex is not HttpRequestException)
        {
            throw HttpServiceHelper.TranslateNetworkException(ex, "empty the trash");
        }
    }

    public async Task CleanupOrphanedPhotosAsync()
    {
        try
        {
            var response = await _httpClient.PostAsync("api/v1/employees/photos/cleanup-orphans", null);
            await HttpServiceHelper.EnsureSuccessOrThrowAsync(response, "clean up orphaned photos");
        }
        catch (Exception ex) when (ex is not HttpRequestException)
        {
            throw HttpServiceHelper.TranslateNetworkException(ex, "clean up orphaned photos");
        }
    }

    public string ResolveThumbnailUrl(string? thumbnailPath, string? photoPath)
    {
        if (!string.IsNullOrWhiteSpace(thumbnailPath))
        {
            return ResolvePhotoUrl(thumbnailPath);
        }

        return ResolvePhotoUrl(photoPath);
    }

    public string ResolvePhotoUrl(string? photoPath)
    {
        if (string.IsNullOrWhiteSpace(photoPath))
        {
            return DefaultAvatar;
        }

        if (photoPath.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || photoPath.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            || photoPath.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            return photoPath;
        }

        var trimmed = photoPath.TrimStart('/');
        if (trimmed.StartsWith("uploads/", StringComparison.OrdinalIgnoreCase) && _httpClient.BaseAddress != null)
        {
            return new Uri(_httpClient.BaseAddress, trimmed).ToString();
        }

        return trimmed;
    }
}
