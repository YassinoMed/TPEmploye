using EmployeeManagement.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace EmployeeManagement.Api.Health;

/// <summary>
/// Verifies that the SQLite database backing the application is reachable.
/// </summary>
public class SqliteHealthCheck : IHealthCheck
{
    private readonly AppDbContext _dbContext;

    public SqliteHealthCheck(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var canConnect = await _dbContext.Database.CanConnectAsync(cancellationToken);

            return canConnect
                ? HealthCheckResult.Healthy("The SQLite database is reachable.")
                : HealthCheckResult.Unhealthy("The SQLite database cannot be reached.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("The SQLite database check failed.", ex);
        }
    }
}
