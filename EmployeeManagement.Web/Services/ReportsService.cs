using System.Net.Http.Json;
using EmployeeManagement.Models;

namespace EmployeeManagement.Web.Services;

public class ReportsService : IReportsService
{
    private readonly HttpClient _httpClient;

    public ReportsService(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    private static string BuildQueryString(DateTime? from, DateTime? to, string? format = null)
    {
        var parts = new List<string>();
        if (from.HasValue)
        {
            parts.Add($"from={from.Value:yyyy-MM-dd}");
        }

        if (to.HasValue)
        {
            parts.Add($"to={to.Value:yyyy-MM-dd}");
        }

        if (!string.IsNullOrWhiteSpace(format))
        {
            parts.Add($"format={Uri.EscapeDataString(format)}");
        }

        return parts.Count == 0 ? string.Empty : "?" + string.Join("&", parts);
    }

    public async Task<DashboardStats> GetDashboardStatsAsync(DateTime? from = null, DateTime? to = null)
    {
        try
        {
            var response = await _httpClient.GetAsync($"api/v1/reports/dashboard{BuildQueryString(from, to)}");
            await HttpServiceHelper.EnsureSuccessOrThrowAsync(response, "load dashboard stats");
            return await response.Content.ReadFromJsonAsync<DashboardStats>()
                ?? new DashboardStats();
        }
        catch (Exception ex) when (ex is not HttpRequestException)
        {
            throw HttpServiceHelper.TranslateNetworkException(ex, "load dashboard stats");
        }
    }

    public async Task<List<DepartmentSummary>> GetDepartmentSummaryAsync(DateTime? from = null, DateTime? to = null)
    {
        try
        {
            var response = await _httpClient.GetAsync($"api/v1/reports/departments{BuildQueryString(from, to)}");
            await HttpServiceHelper.EnsureSuccessOrThrowAsync(response, "load department summary");
            return await response.Content.ReadFromJsonAsync<List<DepartmentSummary>>()
                ?? new List<DepartmentSummary>();
        }
        catch (Exception ex) when (ex is not HttpRequestException)
        {
            throw HttpServiceHelper.TranslateNetworkException(ex, "load department summary");
        }
    }

    public async Task<List<GenderSummary>> GetGenderSummaryAsync(DateTime? from = null, DateTime? to = null)
    {
        try
        {
            var response = await _httpClient.GetAsync($"api/v1/reports/genders{BuildQueryString(from, to)}");
            await HttpServiceHelper.EnsureSuccessOrThrowAsync(response, "load gender summary");
            return await response.Content.ReadFromJsonAsync<List<GenderSummary>>()
                ?? new List<GenderSummary>();
        }
        catch (Exception ex) when (ex is not HttpRequestException)
        {
            throw HttpServiceHelper.TranslateNetworkException(ex, "load gender summary");
        }
    }

    public async Task<byte[]> ExportReportsAsync(DateTime? from = null, DateTime? to = null, string format = "csv")
    {
        try
        {
            var response = await _httpClient.GetAsync($"api/v1/reports/export{BuildQueryString(from, to, format)}");
            await HttpServiceHelper.EnsureSuccessOrThrowAsync(response, "export reports");
            return await response.Content.ReadAsByteArrayAsync();
        }
        catch (Exception ex) when (ex is not HttpRequestException)
        {
            throw HttpServiceHelper.TranslateNetworkException(ex, "export reports");
        }
    }
}
