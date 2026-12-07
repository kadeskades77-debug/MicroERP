using System.Globalization;
using MicroERP.Application.Common.Excel.Interfaces;
using MicroERP.Application.Common.Excel.Models;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto.TopLow;
using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.EmployeeEvaluations.Queries.TopLow;

public class TopLowExcelExportService : ITopLowExcelExportService
{
    private const int DefaultCount = 5;

    // Zero-based column index of "Evaluation Score" in the data rows
    // (Rank, Employee Name, Employee Number, Department, Score).
    private const int ScoreColumnIndex = 4;

    // Display format only: the stored score value stays untouched
    // (no rounding, no conversion to text).
    private const string ScoreNumberFormat = "0.00";

    private readonly ITopLowReportQueries _queries;
    private readonly IExcelExportService _excelExportService;

    public TopLowExcelExportService(
        ITopLowReportQueries queries,
        IExcelExportService excelExportService)
    {
        _queries = queries;
        _excelExportService = excelExportService;
    }


    // =========================================================
    // Single Sheet (Top OR Low)
    // =========================================================

    public async Task<Result<byte[]>> ExportAsync(
        TopLowRankingFilterDto filter,
        string? lang,
        CancellationToken ct = default)
    {
        if (filter == null)
        {
            return Result<byte[]>.Failure(
                "Ranking filter is required.");
        }

        var arabic =
            IsArabic(lang);

        // Single source of truth: same query as the ranking
        // endpoint (validation + ordering + Take(count)).
        var ranking =
            await _queries.GetRankingAsync(
                filter,
                ct);

        if (!ranking.Success)
        {
            return Result<byte[]>.Failure(
                ranking.Message);
        }

        var departmentLabel =
            await _queries.GetDepartmentLabelAsync(
                filter.DepartmentId,
                arabic,
                ct);

        if (!departmentLabel.Success)
        {
            return Result<byte[]>.Failure(
                departmentLabel.Message);
        }

        var sheet =
            BuildSheet(
                filter.Type,
                filter.Period,
                filter.Year,
                filter.Month,
                filter.Quarter,
                filter.HalfYear,
                filter.Count,
                departmentLabel.Data ?? string.Empty,
                ranking.Data ?? new List<TopLowRankingItemDto>(),
                arabic);

        var sheets =
            new List<ExcelSheetData>
            {
                sheet
            };

        return ExportSheets(sheets);
    }


    // =========================================================
    // Combined Workbook (Top sheet THEN Low sheet)
    // =========================================================

    public async Task<Result<byte[]>> ExportCombinedAsync(
        TopLowCombinedExcelFilterDto filter,
        CancellationToken ct = default)
    {
        if (filter == null)
        {
            return Result<byte[]>.Failure(
                "Ranking filter is required.");
        }

        var arabic =
            IsArabic(filter.Lang);

        var topFilter =
            new TopLowRankingFilterDto
            {
                Type =
                    EvaluationRankingType.Top,

                Period =
                    filter.Period,

                Year =
                    filter.Year,

                Month =
                    filter.Month,

                Quarter =
                    filter.Quarter,

                HalfYear =
                    filter.HalfYear,

                DepartmentId =
                    filter.DepartmentId,

                Count =
                    filter.Count
            };

        var lowFilter =
            new TopLowRankingFilterDto
            {
                Type =
                    EvaluationRankingType.Low,

                Period =
                    filter.Period,

                Year =
                    filter.Year,

                Month =
                    filter.Month,

                Quarter =
                    filter.Quarter,

                HalfYear =
                    filter.HalfYear,

                DepartmentId =
                    filter.DepartmentId,

                Count =
                    filter.Count
            };

        var topRanking =
            await _queries.GetRankingAsync(
                topFilter,
                ct);

        if (!topRanking.Success)
        {
            return Result<byte[]>.Failure(
                topRanking.Message);
        }

        var lowRanking =
            await _queries.GetRankingAsync(
                lowFilter,
                ct);

        if (!lowRanking.Success)
        {
            return Result<byte[]>.Failure(
                lowRanking.Message);
        }

        var departmentLabel =
            await _queries.GetDepartmentLabelAsync(
                filter.DepartmentId,
                arabic,
                ct);

        if (!departmentLabel.Success)
        {
            return Result<byte[]>.Failure(
                departmentLabel.Message);
        }

        var sheets =
            new List<ExcelSheetData>
            {
                BuildSheet(
                    EvaluationRankingType.Top,
                    filter.Period,
                    filter.Year,
                    filter.Month,
                    filter.Quarter,
                    filter.HalfYear,
                    filter.Count,
                    departmentLabel.Data ?? string.Empty,
                    topRanking.Data ?? new List<TopLowRankingItemDto>(),
                    arabic),

                BuildSheet(
                    EvaluationRankingType.Low,
                    filter.Period,
                    filter.Year,
                    filter.Month,
                    filter.Quarter,
                    filter.HalfYear,
                    filter.Count,
                    departmentLabel.Data ?? string.Empty,
                    lowRanking.Data ?? new List<TopLowRankingItemDto>(),
                    arabic)
            };

        return ExportSheets(sheets);
    }


    // =========================================================
    // Sheet Builder
    // =========================================================

    private static ExcelSheetData BuildSheet(
        EvaluationRankingType type,
        EvaluationReportPeriod period,
        int year,
        int? month,
        int? quarter,
        int? halfYear,
        int? count,
        string departmentLabel,
        IReadOnlyList<TopLowRankingItemDto> items,
        bool arabic)
    {
        // =====================================================
        // 5-Row Summary Block
        // =====================================================

        var topRows =
            new List<IReadOnlyList<object?>>
            {
                new object[]
                {
                    arabic ? "نوع التقرير" : "Report Type",
                    GetTypeLabel(type, arabic)
                },

                new object[]
                {
                    arabic ? "الفترة" : "Period",
                    BuildPeriodLabel(
                        period,
                        year,
                        month,
                        quarter,
                        halfYear,
                        arabic)
                },

                new object[]
                {
                    arabic ? "القسم" : "Department",
                    departmentLabel
                },

                new object[]
                {
                    arabic ? "العدد" : "Count",
                    count ?? DefaultCount
                },

                new object[]
                {
                    arabic ? "تاريخ الإنشاء" : "Generated At",
                    DateTime.UtcNow.ToString(
                        "yyyy-MM-dd HH:mm 'UTC'",
                        CultureInfo.InvariantCulture)
                }
            };

        // =====================================================
        // Data Rows
        // =====================================================

        var rows =
            items
                .Select(item =>
                    new ExcelSheetRow
                    {
                        Type =
                            ExcelRowType.Data,

                        Values =
                            new object?[]
                            {
                                item.Rank,
                                item.EmployeeName,
                                item.EmployeeId,
                                arabic
                                    ? item.DepartmentNameAr
                                    : item.DepartmentName,
                                item.Score
                            }
                    })
                .ToList();

        return new ExcelSheetData
        {
            SheetName =
                type == EvaluationRankingType.Top
                    ? "Top Employees"
                    : "Low Employees",

            Title =
                GetReportTitle(
                    type,
                    arabic),

            TopRows =
                topRows,

            ColumnNumberFormats =
                new Dictionary<int, string>
                {
                    [ScoreColumnIndex] =
                        ScoreNumberFormat
                },

            Headers =
                arabic
                    ? new[]
                    {
                        "الترتيب",
                        "اسم الموظف",
                        "رقم الموظف",
                        "القسم",
                        "درجة التقييم"
                    }
                    : new[]
                    {
                        "Rank",
                        "Employee Name",
                        "Employee Number",
                        "Department",
                        "Evaluation Score"
                    },

            Rows =
                rows
        };
    }


    // =========================================================
    // Export Helper
    // =========================================================

    private Result<byte[]> ExportSheets(
        IReadOnlyList<ExcelSheetData> sheets)
    {
        var file =
            _excelExportService.Export(sheets);

        if (file == null ||
            file.Length == 0)
        {
            return Result<byte[]>.Failure(
                "Failed to generate top/low evaluation Excel file.");
        }

        return Result<byte[]>.Succeeded(file);
    }


    // =========================================================
    // Label Helpers
    // =========================================================

    private static bool IsArabic(string? lang)
    {
        return string.Equals(
            lang?.Trim(),
            "ar",
            StringComparison.OrdinalIgnoreCase);
    }

    private static string GetTypeLabel(
        EvaluationRankingType type,
        bool arabic)
    {
        if (type == EvaluationRankingType.Top)
        {
            return arabic ? "الأعلى" : "Top";
        }

        return arabic ? "الأدنى" : "Low";
    }

    private static string GetReportTitle(
        EvaluationRankingType type,
        bool arabic)
    {
        if (type == EvaluationRankingType.Top)
        {
            return arabic
                ? "تقرير الموظفين الأعلى"
                : "Top Employees Report";
        }

        return arabic
            ? "تقرير الموظفين الأدنى"
            : "Low Employees Report";
    }

    private static string BuildPeriodLabel(
        EvaluationReportPeriod period,
        int year,
        int? month,
        int? quarter,
        int? halfYear,
        bool arabic)
    {
        var culture =
            new CultureInfo(arabic ? "ar" : "en");

        switch (period)
        {
            case EvaluationReportPeriod.Monthly:

                var monthValue =
                    month ?? 1;

                var monthName =
                    monthValue >= 1 &&
                    monthValue <= 12 &&
                    year >= 1 &&
                    year <= 9999
                        ? new DateTime(year, monthValue, 1)
                            .ToString("MMMM", culture)
                        : monthValue.ToString(culture);

                return arabic
                    ? $"شهري {monthName} {year}"
                    : $"Monthly {monthName} {year}";

            case EvaluationReportPeriod.Quarterly:

                return $"{(arabic ? "ربعي" : "Quarterly")} Q{quarter ?? 1} {year}";

            case EvaluationReportPeriod.HalfYearly:

                return $"{(arabic ? "نصف سنوي" : "Half-Yearly")} H{halfYear ?? 1} {year}";

            default:

                return $"{(arabic ? "سنوي" : "Yearly")} {year}";
        }
    }
}
