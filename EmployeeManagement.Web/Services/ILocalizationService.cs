using Microsoft.JSInterop;

namespace EmployeeManagement.Web.Services;

/// <summary>
/// Simple localization service for UI strings.
/// Stores the selected culture in browser localStorage.
/// </summary>
public interface ILocalizationService
{
    Task<string> GetString(string key, params object[] args);
    Task<IReadOnlyDictionary<string, string>> GetStrings(params string[] keys);
    Task<string> GetCurrentCultureAsync();
    Task SetCultureAsync(string culture);
    Task<IEnumerable<string>> GetSupportedCulturesAsync();
}
