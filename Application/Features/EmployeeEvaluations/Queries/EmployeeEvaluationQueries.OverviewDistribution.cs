using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto.Overview;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.EmployeeEvaluations.Queries;

public partial class EmployeeEvaluationQueries
{
    public async Task<Result<List<OverviewDistributionBucketDto>>>
        GetOverviewDistributionAsync(
            OverviewDistributionFilterDto filter,
            CancellationToken cancellationToken = default)
    {
        if (filter == null)
        {
            return Result<List<OverviewDistributionBucketDto>>
                .Failure(
                    "Report filter is required.");
        }

        if (filter.TemplateId.HasValue)
        {
            var templateExists =
                await _context.EvaluationTemplates
                    .AsNoTracking()
                    .AnyAsync(
                        x => x.Id == filter.TemplateId.Value,
                        cancellationToken);

            if (!templateExists)
            {
                return Result<List<OverviewDistributionBucketDto>>
                    .Failure(
                        "Template not found.");
            }
        }

        var resolution =
            await ResolveOverviewScopeAsync(
                new OverviewPeriodScope(
                    filter.Year,
                    filter.Period,
                    filter.Month,
                    filter.Quarter,
                    filter.HalfYear),
                cancellationToken);

        if (!resolution.Success)
        {
            return Result<List<OverviewDistributionBucketDto>>
                .Failure(
                    resolution.Message);
        }

        var periodIds =
            resolution.Data!.Periods
                .Select(p =>
                    p.Id)
                .ToList();

        var eligibleEmployees =
            ApplyOverviewEligibleEmployees(
                _context.Employees.AsNoTracking());

        var rowsQuery =
            ApplyOverviewApprovedOnly(
                    _context.EmployeeEvaluations
                        .AsNoTracking())
                .Where(x =>
                    periodIds.Contains(x.PeriodId) &&
                    eligibleEmployees.Any(e =>
                        e.Id == x.EmployeeId));

        if (filter.TemplateId.HasValue)
        {
            var templateId =
                filter.TemplateId.Value;

            rowsQuery =
                rowsQuery
                    .Where(x =>
                        x.TemplateId == templateId);
        }

        var storedRates =
            await rowsQuery
                .Select(x =>
                    x.FinalRate)
                .ToListAsync(cancellationToken);

        var counts =
            new Dictionary<FinalRate, int>();

        foreach (var level in Enum.GetValues<FinalRate>())
        {
            counts[level] = 0;
        }

        foreach (var storedRate in storedRates)
        {
            if (counts.ContainsKey(storedRate))
            {
                counts[storedRate]++;
            }
        }

        var total =
            counts.Values.Sum();

        if (total == 0)
        {
            return Result<List<OverviewDistributionBucketDto>>
                .Succeeded(
                    new List<OverviewDistributionBucketDto>());
        }

        var buckets =
            Enum.GetValues<FinalRate>()
                .Select(level =>
                    new OverviewDistributionBucketDto
                    {
                        FinalRate =
                            level,

                        Count =
                            counts[level],

                        Share =
                            Math.Round(
                                100m * counts[level] / total,
                                2)
                    })
                .ToList();

        return Result<List<OverviewDistributionBucketDto>>
            .Succeeded(buckets);
    }
}
