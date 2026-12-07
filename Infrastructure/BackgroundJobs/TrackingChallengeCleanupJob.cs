using MicroERP.Application.Features.Recruitment.BackgroundJobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MicroERP.Infrastructure.BackgroundJobs;

/// <summary>
/// Scheduled retention cleanup for public application-tracking
/// challenges. Registered with the application's hosted services (see
/// Infrastructure DependencyInjection) and runs on startup, then every
/// <see cref="Interval"/>. Cadence is a fixed constant following the
/// established background-job convention (no external scheduler).
/// </summary>
public class TrackingChallengeCleanupJob : BackgroundService
{
    internal static readonly TimeSpan Interval =
        TimeSpan.FromHours(6);

    private readonly IServiceScopeFactory _scopeFactory;

    private readonly ILogger<TrackingChallengeCleanupJob> _logger;

    public TrackingChallengeCleanupJob(
        IServiceScopeFactory scopeFactory,
        ILogger<TrackingChallengeCleanupJob> logger)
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
                        IApplicationTrackingChallengeCleanupService>();

                try
                {
                    await service.CleanupExpiredChallengesAsync(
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
                        "Tracking challenge cleanup execution failed.");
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
                    "Tracking challenge cleanup scope failed.");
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
