using MicroERP.Application.Features.Leaves.EmployeeLeaveBalances.Interfaces;
using MicroERP.Application.Features.Leaves.LeaveCarryForwardLifecycle.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MicroERP.Infrastructure.BackgroundJobs;

/// <summary>
/// Daily trigger for current-year leave balance generation. Deliberately
/// thin: create scope, invoke <see cref="ILeaveBalanceGenerator.GenerateForYearAsync"/>,
/// delay. All entitlement/business logic stays in the generator. Cadence is
/// a fixed 24-hour constant following the established background-job
/// convention (no external scheduler).
/// </summary>
public class YearlyLeaveBalanceJob : BackgroundService
{
    internal static readonly TimeSpan Interval =
        TimeSpan.FromHours(24);

    private readonly IServiceScopeFactory _scopeFactory;

    private readonly ILogger<YearlyLeaveBalanceJob> _logger;

    public YearlyLeaveBalanceJob(
        IServiceScopeFactory scopeFactory,
        ILogger<YearlyLeaveBalanceJob> logger)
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

                var generator = scope.ServiceProvider
                    .GetRequiredService<ILeaveBalanceGenerator>();

                var carryForwardMaintenance = scope.ServiceProvider
                    .GetRequiredService<ILeaveCarryForwardMaintenanceService>();

                try
                {
                    // Current year only - no historical backfill (Q6).
                    await generator.GenerateForYearAsync(
                        DateTime.UtcNow.Year,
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
                        "Yearly leave balance generation failed.");
                }

                try
                {
                    // Q7 (Agent 2): daily pending-generation timing check
                    // (ruling 9/10) + the single expiry pass (ruling 5).
                    // Thin call — all carry-forward logic lives in the
                    // maintenance service; phases are idempotent and
                    // independently failure-isolated there.
                    await carryForwardMaintenance.RunDailyMaintenanceAsync(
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
                        "Q7 carry-forward daily maintenance failed.");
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
                    "Yearly leave balance generation scope failed.");
            }

            try
            {
                await Task.Delay(
                    Interval,
                    stoppingToken);
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }
}
