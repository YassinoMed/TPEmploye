using EmployeeManagement.Api.Services;

namespace EmployeeManagement.Api.Observability;

/// <summary>
/// Daily maintenance: purges audit entries past the retention window and removes
/// expired/consumed authentication tokens and blacklist entries.
/// </summary>
public sealed class MaintenanceHostedService : BackgroundService
{
    private static readonly TimeSpan InitialDelay = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan Interval = TimeSpan.FromHours(24);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<MaintenanceHostedService> _logger;

    public MaintenanceHostedService(
        IServiceScopeFactory scopeFactory,
        ILogger<MaintenanceHostedService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(InitialDelay, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        using var timer = new PeriodicTimer(Interval);

        do
        {
            await RunOnceAsync(stoppingToken);
        }
        while (await WaitForNextTickAsync(timer, stoppingToken));
    }

    private async Task RunOnceAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();

            var auditService = scope.ServiceProvider.GetRequiredService<IAuditService>();
            var purged = await auditService.PurgeExpiredAsync(stoppingToken);

            var tokenService = scope.ServiceProvider.GetRequiredService<IAuthTokenService>();
            var cleaned = await tokenService.CleanupExpiredAsync(stoppingToken);

            if (purged > 0 || cleaned > 0)
            {
                _logger.LogInformation(
                    "Maintenance removed {AuditEntries} expired audit entries and {Tokens} expired authentication tokens.",
                    purged,
                    cleaned);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Host is shutting down.
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "The daily maintenance pass failed.");
        }
    }

    private static async Task<bool> WaitForNextTickAsync(
        PeriodicTimer timer,
        CancellationToken stoppingToken)
    {
        try
        {
            return await timer.WaitForNextTickAsync(stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }
}
