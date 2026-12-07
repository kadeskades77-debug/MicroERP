using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto.TopLow;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.EmployeeEvaluations.Queries.TopLow;

public class TopLowReportQueries : ITopLowReportQueries
{
    private const int DefaultCount = 5;
    private const int MinCount = 1;
    private const int MaxCount = 20;

    private readonly IApplicationDbContext _context;

    public TopLowReportQueries(IApplicationDbContext context)
    {
        _context = context;
    }


    // =========================================================
    // Top / Low Ranking
    // =========================================================

    public async Task<Result<List<TopLowRankingItemDto>>> GetRankingAsync(
        TopLowRankingFilterDto filter,
        CancellationToken ct = default)
    {
        if (filter == null)
        {
            return Result<List<TopLowRankingItemDto>>.Failure(
                "Ranking filter is required.");
        }

        if (!Enum.IsDefined(
                typeof(EvaluationRankingType),
                filter.Type))
        {
            return Result<List<TopLowRankingItemDto>>.Failure(
                "Invalid evaluation ranking type.");
        }

        if (!Enum.IsDefined(
                typeof(EvaluationReportPeriod),
                filter.Period))
        {
            return Result<List<TopLowRankingItemDto>>.Failure(
                "Invalid evaluation report period.");
        }

        if (filter.Year < 1)
        {
            return Result<List<TopLowRankingItemDto>>.Failure(
                "Year must be greater than zero.");
        }

        if (filter.Year > 9999)
        {
            return Result<List<TopLowRankingItemDto>>.Failure(
                "Year must be between 1 and 9999.");
        }

        var selectionError =
            ValidatePeriodSelection(filter);

        if (selectionError != null)
        {
            return Result<List<TopLowRankingItemDto>>.Failure(
                selectionError);
        }

        var count =
            filter.Count ?? DefaultCount;

        if (count < MinCount ||
            count > MaxCount)
        {
            return Result<List<TopLowRankingItemDto>>.Failure(
                "Ranking count must be between 1 and 20.");
        }

        if (filter.DepartmentId.HasValue)
        {
            var departmentExists =
                await _context.Departments
                    .AsNoTracking()
                    .AnyAsync(
                        x => x.Id == filter.DepartmentId.Value,
                        ct);

            if (!departmentExists)
            {
                return Result<List<TopLowRankingItemDto>>.Failure(
                    "Department not found.");
            }
        }

        // =========================================================
        // Resolve Calendar Range
        // =========================================================

        var (firstMonth, lastMonth) =
            GetMonthRange(filter);

        var rangeStart =
            new DateOnly(filter.Year, firstMonth, 1);

        var rangeEnd =
            new DateOnly(
                filter.Year,
                lastMonth,
                DateTime.DaysInMonth(filter.Year, lastMonth));

        // =========================================================
        // Evaluation Period Validation
        // (a) exists -> (b) all Closed -> (c) none in the future)
        // =========================================================

        var periods =
            await _context.EvaluationPeriods
                .AsNoTracking()
                .Where(p =>
                    p.StartDate <= rangeEnd &&
                    p.EndDate >= rangeStart)
                .Select(p => new
                {
                    p.Id,
                    p.StartDate,
                    p.Status
                })
                .ToListAsync(ct);

        if (periods.Count == 0)
        {
            return Result<List<TopLowRankingItemDto>>.Failure(
                "No evaluation period found for the requested period.");
        }

        if (periods.Any(p =>
                p.Status !=
                EvaluationPeriodStatus.Closed))
        {
            return Result<List<TopLowRankingItemDto>>.Failure(
                "Only closed evaluation periods can be used for Top/Low reports.");
        }

        var today =
            DateOnly.FromDateTime(DateTime.Today);

        if (periods.Any(p =>
                p.StartDate > today))
        {
            return Result<List<TopLowRankingItemDto>>.Failure(
                "Future evaluation periods cannot be used for Top/Low reports.");
        }

        var periodIds =
            periods
                .Select(p => p.Id)
                .ToList();

        // =========================================================
        // Approved Evaluations In Scope
        // =========================================================

        var evaluations =
            _context.EmployeeEvaluations
                .AsNoTracking()
                .Where(x =>
                    x.Status ==
                        EmployeeEvaluationStatus.Approved
                    &&
                    periodIds.Contains(x.PeriodId));

        if (filter.DepartmentId.HasValue)
        {
            var departmentId =
                filter.DepartmentId.Value;

            evaluations =
                evaluations.Where(x =>
                    x.Employee.DepartmentId == departmentId);
        }

        var rows =
            await evaluations
                .Select(x => new
                {
                    x.EmployeeId,

                    EmployeeName =
                        x.Employee.User.FullName,

                    DepartmentId =
                        x.Employee.DepartmentId,

                    DepartmentName =
                        x.Employee.Department.NameEn,

                    DepartmentNameAr =
                        x.Employee.Department.NameAr,

                    x.TotalScore
                })
                .ToListAsync(ct);

        // =========================================================
        // Aggregate Per Employee
        // =========================================================

        var items =
            rows
                .GroupBy(x => x.EmployeeId)
                .Select(group =>
                {
                    var first =
                        group.First();

                    var scores =
                        group
                            .Select(x => x.TotalScore)
                            .ToList();

                    var score =
                        scores.Count == 1
                            ? scores[0]
                            : Math.Round(
                                scores.Average(),
                                2);

                    return new TopLowRankingItemDto
                    {
                        EmployeeId =
                            first.EmployeeId,

                        EmployeeName =
                            first.EmployeeName,

                        DepartmentId =
                            first.DepartmentId,

                        DepartmentName =
                            first.DepartmentName,

                        DepartmentNameAr =
                            first.DepartmentNameAr,

                        Score =
                            score,

                        Type =
                            filter.Type
                    };
                })
                .ToList();

        // =========================================================
        // Ordering + Take(count) + Strict Rank
        // =========================================================

        var ordered =
            filter.Type == EvaluationRankingType.Top
                ? items
                    .OrderByDescending(x => x.Score)
                    .ThenBy(x => x.EmployeeName)
                    .ThenBy(x => x.EmployeeId)
                    .ToList()

                : items
                    .OrderBy(x => x.Score)
                    .ThenBy(x => x.EmployeeName)
                    .ThenBy(x => x.EmployeeId)
                    .ToList();

        var ranked =
            ordered
                .Take(count)
                .Select((x, index) =>
                {
                    x.Rank =
                        index + 1;

                    return x;
                })
                .ToList();

        return Result<List<TopLowRankingItemDto>>
            .Succeeded(ranked);
    }


    // =========================================================
    // Department Label (Excel summary block)
    // =========================================================

    public async Task<Result<string>> GetDepartmentLabelAsync(
        int? departmentId,
        bool arabic,
        CancellationToken ct = default)
    {
        if (!departmentId.HasValue)
        {
            return Result<string>.Succeeded(
                arabic
                    ? "جميع الأقسام"
                    : "All Departments");
        }

        var department =
            await _context.Departments
                .AsNoTracking()
                .Where(x => x.Id == departmentId.Value)
                .Select(x => new
                {
                    x.NameEn,
                    x.NameAr
                })
                .FirstOrDefaultAsync(ct);

        if (department == null)
        {
            return Result<string>.Failure(
                "Department not found.");
        }

        return Result<string>.Succeeded(
            arabic
                ? department.NameAr
                : department.NameEn);
    }


    // =========================================================
    // Validation Helpers
    // =========================================================

    private static string? ValidatePeriodSelection(
        TopLowRankingFilterDto filter)
    {
        switch (filter.Period)
        {
            case EvaluationReportPeriod.Monthly:

                if (!filter.Month.HasValue)
                {
                    return "Month is required for monthly reports.";
                }

                if (filter.Month.Value < 1 ||
                    filter.Month.Value > 12)
                {
                    return "Month must be between 1 and 12.";
                }

                return null;

            case EvaluationReportPeriod.Quarterly:

                if (!filter.Quarter.HasValue)
                {
                    return "Quarter is required for quarterly reports.";
                }

                if (filter.Quarter.Value < 1 ||
                    filter.Quarter.Value > 4)
                {
                    return "Quarter must be between 1 and 4.";
                }

                return null;

            case EvaluationReportPeriod.HalfYearly:

                if (!filter.HalfYear.HasValue)
                {
                    return "Half-year is required for half-yearly reports.";
                }

                if (filter.HalfYear.Value < 1 ||
                    filter.HalfYear.Value > 2)
                {
                    return "Half-year must be between 1 and 2.";
                }

                return null;

            default:

                // Extraneous Month/Quarter/HalfYear values that do
                // not apply to the selected period are ignored.
                return null;
        }
    }


    // =========================================================
    // Range Helpers
    // =========================================================

    private static (int FirstMonth, int LastMonth)
        GetMonthRange(TopLowRankingFilterDto filter)
    {
        switch (filter.Period)
        {
            case EvaluationReportPeriod.Monthly:

                var month =
                    filter.Month ?? 1;

                return (month, month);

            case EvaluationReportPeriod.Quarterly:

                var quarterStart =
                    (((filter.Quarter ?? 1) - 1) * 3) + 1;

                return (quarterStart, quarterStart + 2);

            case EvaluationReportPeriod.HalfYearly:

                var halfYearStart =
                    (((filter.HalfYear ?? 1) - 1) * 6) + 1;

                return (halfYearStart, halfYearStart + 5);

            default:

                return (1, 12);
        }
    }
}
