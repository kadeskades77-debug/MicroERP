using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Features.WorkforceHistory.DTOs;
using MicroERP.Application.Features.WorkforceHistory.Interfaces;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace MicroERP.Infrastructure.BackgroundJobs;

public class WorkforceHistoryMonthlyJob : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;

    public WorkforceHistoryMonthlyJob(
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

                var queries =
                    scope.ServiceProvider
                    .GetRequiredService<IWorkforceHistoryQueries>();

                var service =
                    scope.ServiceProvider
                    .GetRequiredService<IWorkforceHistoryService>();

                var today = DateTime.Today;

                if (today.Day == 1)
                {
                    var previousMonth = today.AddMonths(-1);
                    var year = previousMonth.Year;
                    var month = previousMonth.Month;

                    if (!await queries.ExistsAsync(
                            year, month, null, stoppingToken))
                    {
                        var employeeCount =
                            await context.Employees
                            .Where(x =>
                                x.Status == EmployeeStatus.Active ||
                                x.Status == EmployeeStatus.OnLeave ||
                                x.Status == EmployeeStatus.Deactivated)
                            .CountAsync(stoppingToken);

                        await service.CreateAsync(
                            new CreateWorkforceHistoryDto
                            {
                                Year = year,
                                Month = month,
                                EmployeeCount = employeeCount
                            },
                            stoppingToken);
                    }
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
