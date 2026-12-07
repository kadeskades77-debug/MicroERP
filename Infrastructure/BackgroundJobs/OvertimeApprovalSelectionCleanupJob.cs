using MicroERP.Application.Features.EmployeeAttendance.Attendance.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MicroERP.Infrastructure.BackgroundJobs;

/// <summary>
/// Hourly retention cleanup for server-side overtime approval selection
/// snapshots. Runs on startup, then every <see cref="Interval"/>.
/// </summary>
public class OvertimeApprovalSelectionCleanupJob : BackgroundService
{
    internal static readonly TimeSpan Interval =
        TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _scopeFactory;

    private readonly ILogger<OvertimeApprovalSelectionCleanupJob> _logger;

    public OvertimeApprovalSelectionCleanupJob(
        IServiceScopeFactory scopeFactory,
        ILogger<OvertimeApprovalSelectionCleanupJob> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();

                var service =
                    scope.ServiceProvider
                    .GetRequiredService<
                        IOvertimeApprovalSelectionCleanupService>();

                try
                {
                    await service.CleanupExpiredSelectionsAsync(
                        stoppingToken);
                }
                catch (OperationCanceledException)
                    when (stoppingToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.LogError(
                        ex,
                        "Overtime approval selection cleanup failed.");
                }
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Overtime approval selection cleanup scope failed.");
            }

            try
            {
                await Task.Delay(Interval, stoppingToken);
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }
}
