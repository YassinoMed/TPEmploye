using EmployeeManagement.Api.Data;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace EmployeeManagement.Api.Health;

/// <summary>
/// Verifies that the managed photo storage directory exists and is writable.
/// </summary>
public class PhotoStorageHealthCheck : IHealthCheck
{
    private readonly string _photoDirectory;

    public PhotoStorageHealthCheck(IWebHostEnvironment environment)
    {
        var webRoot = !string.IsNullOrWhiteSpace(environment.WebRootPath)
            ? environment.WebRootPath
            : Path.Combine(environment.ContentRootPath, "wwwroot");

        _photoDirectory = Path.Combine(webRoot, "uploads", "employees");
    }

    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            Directory.CreateDirectory(_photoDirectory);

            var probePath = Path.Combine(_photoDirectory, $".healthcheck-{Guid.NewGuid():N}.tmp");
            File.WriteAllText(probePath, "ok");
            File.Delete(probePath);

            return Task.FromResult(HealthCheckResult.Healthy(
                $"The photo storage directory '{_photoDirectory}' is writable."));
        }
        catch (Exception ex)
        {
            return Task.FromResult(HealthCheckResult.Unhealthy(
                $"The photo storage directory '{_photoDirectory}' is not writable.", ex));
        }
    }
}
