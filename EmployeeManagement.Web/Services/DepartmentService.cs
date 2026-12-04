using System.Net;
using System.Net.Http.Json;
using EmployeeManagement.Models;

namespace EmployeeManagement.Web.Services;

public class DepartmentService : IDepartmentService
{
    private readonly HttpClient _httpClient;

    public DepartmentService(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<IEnumerable<Department>> GetDepartments()
    {
        try
        {
            var response = await _httpClient.GetAsync("api/v1/departments");
            await HttpServiceHelper.EnsureSuccessOrThrowAsync(response, "load departments");
            var departments = await response.Content.ReadFromJsonAsync<Department[]>();
            return departments ?? Array.Empty<Department>();
        }
        catch (Exception ex) when (ex is not HttpRequestException)
        {
            throw HttpServiceHelper.TranslateNetworkException(ex, "load departments");
        }
    }

    public async Task<Department?> GetDepartment(int id)
    {
        try
        {
            var response = await _httpClient.GetAsync($"api/v1/departments/{id}");
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            await HttpServiceHelper.EnsureSuccessOrThrowAsync(response, $"load department #{id}");
            return await response.Content.ReadFromJsonAsync<Department>();
        }
        catch (Exception ex) when (ex is not HttpRequestException)
        {
            throw HttpServiceHelper.TranslateNetworkException(ex, $"load department #{id}");
        }
    }

    public async Task<Department> CreateDepartment(Department department)
    {
        try
        {
            var response = await _httpClient.PostAsJsonAsync("api/v1/departments", department);
            await HttpServiceHelper.EnsureSuccessOrThrowAsync(response, "create department");
            var created = await response.Content.ReadFromJsonAsync<Department>();
            return created ?? throw new HttpRequestException("API returned an empty response after creating department.");
        }
        catch (Exception ex) when (ex is not HttpRequestException)
        {
            throw HttpServiceHelper.TranslateNetworkException(ex, "create department");
        }
    }

    public async Task<Department> UpdateDepartment(Department department)
    {
        try
        {
            var response = await _httpClient.PutAsJsonAsync($"api/v1/departments/{department.DepartmentId}", department);
            await HttpServiceHelper.EnsureSuccessOrThrowAsync(response, $"update department #{department.DepartmentId}");
            var updated = await response.Content.ReadFromJsonAsync<Department>();
            return updated ?? throw new HttpRequestException("API returned an empty response after updating department.");
        }
        catch (Exception ex) when (ex is not HttpRequestException)
        {
            throw HttpServiceHelper.TranslateNetworkException(ex, $"update department #{department.DepartmentId}");
        }
    }

    public async Task DeleteDepartment(int id)
    {
        try
        {
            var response = await _httpClient.DeleteAsync($"api/v1/departments/{id}");
            await HttpServiceHelper.EnsureSuccessOrThrowAsync(response, $"delete department #{id}");
        }
        catch (Exception ex) when (ex is not HttpRequestException)
        {
            throw HttpServiceHelper.TranslateNetworkException(ex, $"delete department #{id}");
        }
    }

    public async Task<byte[]> ExportDepartmentsAsync(string format = "csv")
    {
        try
        {
            var response = await _httpClient.GetAsync($"api/v1/departments/export?format={Uri.EscapeDataString(format)}");
            await HttpServiceHelper.EnsureSuccessOrThrowAsync(response, "export departments");
            return await response.Content.ReadAsByteArrayAsync();
        }
        catch (Exception ex) when (ex is not HttpRequestException)
        {
            throw HttpServiceHelper.TranslateNetworkException(ex, "export departments");
        }
    }
}

