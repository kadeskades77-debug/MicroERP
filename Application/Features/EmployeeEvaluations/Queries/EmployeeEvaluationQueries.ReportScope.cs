using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.EmployeeEvaluations.Queries;

public partial class EmployeeEvaluationQueries
{
    // =========================================================
    // Closed Evaluation Period Scope Guard
    // Report queries and Excel exports must only target existing
    // Closed evaluation periods that have already started.
    // Checks (in order): (a) scope contains a period row,
    // (b) every period in scope is Closed, (c) no period starts
    // in the future. A scope without any period row must fail so
    // a missing period is never reported as an empty result.
    // =========================================================

    private async Task<string?> EnsureReportScopeIsClosedAsync(
        int? year,
        EvaluationReportPeriod period,
        int? month,
        int? quarter,
        int? halfYear,
        CancellationToken ct)
    {
        var months = GetMonthsInScope(period, month, quarter, halfYear);

        var query =
            _context.EvaluationPeriods
                .Where(p => months.Contains(p.StartDate.Month));

        if (year.HasValue)
        {
            query =
                query.Where(p =>
                    p.StartDate.Year == year.Value);
        }

        var periods =
            await query
                .Select(p => new
                {
                    p.StartDate,
                    p.Status,
                })
                .ToListAsync(ct);

        if (periods.Count == 0)
        {
            return "No evaluation period exists for the requested scope. Only closed evaluation periods are available for reports.";
        }

        if (periods.Any(p =>
                p.Status != EvaluationPeriodStatus.Closed))
        {
            return "The requested scope includes an evaluation period that is not closed. Only closed evaluation periods are available for reports.";
        }

        var today =
            DateOnly.FromDateTime(DateTime.Today);

        if (periods.Any(p =>
                p.StartDate > today))
        {
            return "Future evaluation periods cannot be used for reports.";
        }

        return null;
    }

    private static List<int> GetMonthsInScope(
        EvaluationReportPeriod period,
        int? month,
        int? quarter,
        int? halfYear)
    {
        return period switch
        {
            EvaluationReportPeriod.Monthly =>
                month.HasValue
                    ? [month.Value]
                    : Enumerable.Range(1, 12).ToList(),

            EvaluationReportPeriod.Quarterly =>
                quarter.HasValue
                    ? Enumerable
                        .Range(((quarter.Value - 1) * 3) + 1, 3)
                        .ToList()
                    : Enumerable.Range(1, 12).ToList(),

            EvaluationReportPeriod.HalfYearly =>
                halfYear switch
                {
                    1 => Enumerable.Range(1, 6).ToList(),
                    2 => Enumerable.Range(7, 6).ToList(),
                    _ => Enumerable.Range(1, 12).ToList()
                },

            EvaluationReportPeriod.Yearly =>
                Enumerable.Range(1, 12).ToList(),

            _ =>
                Enumerable.Range(1, 12).ToList()
        };
    }
}
