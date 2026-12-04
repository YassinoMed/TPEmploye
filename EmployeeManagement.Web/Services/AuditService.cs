using System.Net.Http.Json;
using EmployeeManagement.Models;

namespace EmployeeManagement.Web.Services;

public class AuditService : IAuditService
{
    private readonly HttpClient _httpClient;

    public AuditService(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<PagedResult<AuditLog>> GetAuditLogsAsync(AuditQueryParameters parameters)
    {
        try
        {
            var response = await _httpClient.GetAsync($"api/v1/audit/paged{BuildQueryString(parameters)}");
            await HttpServiceHelper.EnsureSuccessOrThrowAsync(response, "load audit logs");
            return await response.Content.ReadFromJsonAsync<PagedResult<AuditLog>>()
                ?? new PagedResult<AuditLog>();
        }
        catch (Exception ex) when (ex is not HttpRequestException)
        {
            throw HttpServiceHelper.TranslateNetworkException(ex, "load audit logs");
        }
    }

    public async Task<AuditFilters> GetFiltersAsync()
    {
        try
        {
            var response = await _httpClient.GetAsync("api/v1/audit/filters");
            await HttpServiceHelper.EnsureSuccessOrThrowAsync(response, "load audit filters");
            return await response.Content.ReadFromJsonAsync<AuditFilters>() ?? new AuditFilters();
        }
        catch (Exception ex) when (ex is not HttpRequestException)
        {
            throw HttpServiceHelper.TranslateNetworkException(ex, "load audit filters");
        }
    }

    public async Task<byte[]> ExportAuditLogsAsync(AuditQueryParameters parameters)
    {
        try
        {
            var response = await _httpClient.GetAsync($"api/v1/audit/export{BuildQueryString(parameters)}");
            await HttpServiceHelper.EnsureSuccessOrThrowAsync(response, "export audit logs");
            return await response.Content.ReadAsByteArrayAsync();
        }
        catch (Exception ex) when (ex is not HttpRequestException)
        {
            throw HttpServiceHelper.TranslateNetworkException(ex, "export audit logs");
        }
    }

    private static string BuildQueryString(AuditQueryParameters parameters)
    {
        var query = new Dictionary<string, string?>
        {
            ["entityType"] = parameters.EntityType,
            ["entityId"] = parameters.EntityId?.ToString(),
            ["action"] = parameters.Action,
            ["createdBy"] = parameters.CreatedBy,
            ["from"] = parameters.From?.ToString("yyyy-MM-dd"),
            ["to"] = parameters.To?.ToString("yyyy-MM-dd")
        };

        var queryString = string.Join("&",
            query.Where(kv => !string.IsNullOrWhiteSpace(kv.Value))
                 .Select(kv => $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value!)}"));

        return queryString.Length == 0 ? string.Empty : "?" + queryString;
    }
}
