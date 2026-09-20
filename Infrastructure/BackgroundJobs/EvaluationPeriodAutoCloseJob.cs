using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Features.EmployeeEvaluations.Interfaces;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace MicroERP.Infrastructure.BackgroundJobs;

public class EvaluationPeriodAutoCloseJob : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;

    public EvaluationPeriodAutoCloseJob(
        IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();

                var context =
                    scope.ServiceProvider
                    .GetRequiredService<IApplicationDbContext>();

                var service =
                    scope.ServiceProvider
                    .GetRequiredService<IEvaluationPeriodService>();

                var today = DateOnly.FromDateTime(
                    DateTime.Today);

                var periodsToClose =
                    await context.EvaluationPeriods
                        .Where(x =>
                            x.Status == EvaluationPeriodStatus.Open &&
                            x.EndDate <= today)
                        .Select(x => x.Id)
                        .ToListAsync(stoppingToken);

                foreach (var periodId in periodsToClose)
                {
                    await service.CloseAsync(
                        periodId, stoppingToken);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.Message);
            }

            await Task.Delay(
                TimeSpan.FromHours(12),
                stoppingToken);
        }
    }
}
