using System.Globalization;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using MicroERP.Application.Common.Excel.Models;
using MicroERP.Application.Common.Excel.Services;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto.TopLow;
using MicroERP.Application.Features.EmployeeEvaluations.Queries.TopLow;
using MicroERP.Domin.Enums;
using Xunit;

namespace MicroERP.SelfServiceTests;

// =========================================================
// Top/Low Excel export audit items 7-9:
//   7. score cells carry an Excel number format that displays two
//      decimal places while the stored numeric value is untouched;
//   8. each sheet carries a bilingual (en/ar) report title;
//   9. "Generated At" is produced from DateTime.UtcNow with an
//      explicit UTC marker in the value.
// The real ExcelExportService is used end to end; only the ranking
// queries are faked with canned data. A default-behavior test proves
// the additive shared Excel changes are no-ops when unused.
// =========================================================
public sealed class TopLowExcelExportTests
{
    private const string EnglishScoreHeader = "Evaluation Score";

    private readonly FakeTopLowQueries _queries = new();

    private readonly TopLowExcelExportService _exportService;

    public TopLowExcelExportTests()
    {
        _exportService = new TopLowExcelExportService(
            _queries,
            new ExcelExportService());
    }


    // =========================================================
    // Item 7 - score number format
    // =========================================================

    [Theory]
    [InlineData(EvaluationRankingType.Top, "Top Employees")]
    [InlineData(EvaluationRankingType.Low, "Low Employees")]
    public async Task ExportAsync_ScoreCells_UseTwoDecimalNumberFormat_ValueUnchanged(
        EvaluationRankingType type,
        string sheetName)
    {
        using var workbook = await ExportAsync(type, lang: "en");
        var sheet = workbook.Worksheet(sheetName);

        var headerRow = FindRow(sheet, column: 1, "Rank");
        Assert.True(headerRow > 0, "Header row not found.");
        Assert.Equal(
            EnglishScoreHeader,
            sheet.Cell(headerRow, 5).GetString());

        var firstDataRow = headerRow + 1;

        // Display format is 0.00 ...
        Assert.Equal(
            "0.00",
            sheet.Cell(firstDataRow, 5).Style.NumberFormat.Format);
        Assert.Equal(
            "0.00",
            sheet.Cell(firstDataRow + 1, 5).Style.NumberFormat.Format);
        Assert.Equal(
            "0.00",
            sheet.Cell(firstDataRow + 2, 5).Style.NumberFormat.Format);

        // ... while the stored values keep full precision (no rounding,
        // no conversion to text).
        Assert.Equal(
            85.5m,
            sheet.Cell(firstDataRow, 5).GetValue<decimal>());
        Assert.Equal(
            92.25m,
            sheet.Cell(firstDataRow + 1, 5).GetValue<decimal>());
        Assert.Equal(
            87.3333m,
            sheet.Cell(firstDataRow + 2, 5).GetValue<decimal>());
    }


    // =========================================================
    // Item 8 - report title (en + ar, per sheet type)
    // =========================================================

    [Theory]
    [InlineData(EvaluationRankingType.Top, "Top Employees", "Top Employees Report")]
    [InlineData(EvaluationRankingType.Low, "Low Employees", "Low Employees Report")]
    public async Task ExportAsync_IncludesEnglishReportTitle(
        EvaluationRankingType type,
        string sheetName,
        string expectedTitle)
    {
        using var workbook = await ExportAsync(type, lang: "en");
        var sheet = workbook.Worksheet(sheetName);

        Assert.Equal(expectedTitle, sheet.Cell(1, 1).GetString());
    }

    [Theory]
    [InlineData(EvaluationRankingType.Top, "Top Employees", "تقرير الموظفين الأعلى")]
    [InlineData(EvaluationRankingType.Low, "Low Employees", "تقرير الموظفين الأدنى")]
    public async Task ExportAsync_IncludesArabicReportTitle(
        EvaluationRankingType type,
        string sheetName,
        string expectedTitle)
    {
        using var workbook = await ExportAsync(type, lang: "ar");
        var sheet = workbook.Worksheet(sheetName);

        Assert.Equal(expectedTitle, sheet.Cell(1, 1).GetString());

        // Arabic column headers are still rendered below the title.
        var headerRow = FindRow(sheet, column: 1, "الترتيب");
        Assert.True(headerRow > 1, "Arabic header row not found below the title.");
        Assert.Equal(
            "درجة التقييم",
            sheet.Cell(headerRow, 5).GetString());
    }

    [Theory]
    [InlineData("en", "Top Employees Report")]
    [InlineData("ar", "تقرير الموظفين الأعلى")]
    public async Task ExportCombinedAsync_EachSheet_HasItsOwnTitle(
        string lang,
        string expectedTopTitle)
    {
        var result = await _exportService.ExportCombinedAsync(
            new TopLowCombinedExcelFilterDto
            {
                Period = EvaluationReportPeriod.Yearly,
                Year = 2025,
                Lang = lang,
            });

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);

        using var workbook = new XLWorkbook(new MemoryStream(result.Data));

        Assert.Equal(
            new[] { "Top Employees", "Low Employees" },
            workbook.Worksheets.Select(ws => ws.Name));

        Assert.Equal(
            expectedTopTitle,
            workbook.Worksheet("Top Employees").Cell(1, 1).GetString());

        var expectedLowTitle = lang == "ar"
            ? "تقرير الموظفين الأدنى"
            : "Low Employees Report";

        Assert.Equal(
            expectedLowTitle,
            workbook.Worksheet("Low Employees").Cell(1, 1).GetString());
    }


    // =========================================================
    // Item 9 - Generated At is UTC with an explicit marker
    // =========================================================

    [Theory]
    [InlineData("en", "Generated At")]
    [InlineData("ar", "تاريخ الإنشاء")]
    public async Task ExportAsync_GeneratedAt_UsesUtcWithExplicitMarker(
        string lang,
        string expectedLabel)
    {
        var beforeUtc = DateTime.UtcNow;

        using var workbook = await ExportAsync(
            EvaluationRankingType.Top,
            lang);

        var afterUtc = DateTime.UtcNow;

        var sheet = workbook.Worksheet("Top Employees");

        var labelRow = FindRow(sheet, column: 1, expectedLabel);
        Assert.True(labelRow > 0, $"'{expectedLabel}' label row not found.");

        var value = sheet.Cell(labelRow, 2).GetString();

        var match = Regex.Match(
            value,
            @"^\d{4}-\d{2}-\d{2} \d{2}:\d{2} UTC$");

        Assert.True(
            match.Success,
            $"'Generated At' value must be UTC with an explicit marker, but was: '{value}'");

        var parsedUtc = DateTime.ParseExact(
            value[..^4],
            "yyyy-MM-dd HH:mm",
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);

        // Minute-precision value must sit inside the export window
        // (small tolerance for the truncated minute boundary).
        Assert.InRange(
            parsedUtc,
            beforeUtc.AddMinutes(-2),
            afterUtc.AddMinutes(2));
    }


    // =========================================================
    // Preserved contract: names, metadata, headers, ordering, values
    // =========================================================

    [Fact]
    public async Task ExportAsync_PreservesSheetNameMetadataHeadersAndRowOrder()
    {
        using var workbook = await ExportAsync(
            EvaluationRankingType.Top,
            lang: "en");

        Assert.Equal(
            "Top Employees",
            workbook.Worksheets.Single().Name);

        var sheet = workbook.Worksheet("Top Employees");

        // Title row, then the existing 5-row metadata block.
        Assert.Equal("Top Employees Report", sheet.Cell(1, 1).GetString());
        Assert.Equal("Report Type", sheet.Cell(2, 1).GetString());
        Assert.Equal("Top", sheet.Cell(2, 2).GetString());
        Assert.Equal("Period", sheet.Cell(3, 1).GetString());
        Assert.Equal("Yearly 2025", sheet.Cell(3, 2).GetString());
        Assert.Equal("Department", sheet.Cell(4, 1).GetString());
        Assert.Equal("Engineering", sheet.Cell(4, 2).GetString());
        Assert.Equal("Count", sheet.Cell(5, 1).GetString());
        Assert.Equal("Generated At", sheet.Cell(6, 1).GetString());

        // Column headers unchanged.
        var headerRow = FindRow(sheet, column: 1, "Rank");
        Assert.Equal(7, headerRow);

        var expectedHeaders = new[]
        {
            "Rank",
            "Employee Name",
            "Employee Number",
            "Department",
            EnglishScoreHeader,
        };

        for (var column = 0; column < expectedHeaders.Length; column++)
        {
            Assert.Equal(
                expectedHeaders[column],
                sheet.Cell(headerRow, column + 1).GetString());
        }

        // Row ordering and raw score values unchanged (no re-sorting,
        // no rounding beyond the source data).
        var firstDataRow = headerRow + 1;

        Assert.Equal(1, sheet.Cell(firstDataRow, 1).GetValue<int>());
        Assert.Equal("Alice", sheet.Cell(firstDataRow, 2).GetString());
        Assert.Equal(85.5m, sheet.Cell(firstDataRow, 5).GetValue<decimal>());

        Assert.Equal(2, sheet.Cell(firstDataRow + 1, 1).GetValue<int>());
        Assert.Equal("Bob", sheet.Cell(firstDataRow + 1, 2).GetString());
        Assert.Equal(92.25m, sheet.Cell(firstDataRow + 1, 5).GetValue<decimal>());

        Assert.Equal(3, sheet.Cell(firstDataRow + 2, 1).GetValue<int>());
        Assert.Equal("Carol", sheet.Cell(firstDataRow + 2, 2).GetString());
        Assert.Equal(87.3333m, sheet.Cell(firstDataRow + 2, 5).GetValue<decimal>());
    }


    // =========================================================
    // Shared Excel defaults stay untouched when the new options
    // are not used (items 7/8 are strictly opt-in)
    // =========================================================

    [Fact]
    public void ExcelExportService_WithoutTitleAndNumberFormats_DefaultLayoutUnchanged()
    {
        var sheetData = new ExcelSheetData
        {
            SheetName = "Plain",

            Headers = ["Name", "Amount"],

            Rows =
            [
                new ExcelSheetRow
                {
                    Type = ExcelRowType.Data,
                    Values = ["Employee A", 85.5m],
                },
            ],
        };

        var bytes = new ExcelExportService().Export(sheetData);

        Assert.NotNull(bytes);
        Assert.NotEmpty(bytes);

        using var workbook = new XLWorkbook(new MemoryStream(bytes));
        var sheet = workbook.Worksheet("Plain");

        // No title row is inserted: headers still start at row 1.
        Assert.Equal("Name", sheet.Cell(1, 1).GetString());
        Assert.Equal("Amount", sheet.Cell(1, 2).GetString());

        // No number format is applied: the cell keeps its untouched
        // default format (ClosedXML reports it as an empty string),
        // and the value is unchanged.
        Assert.True(
            string.IsNullOrEmpty(
                sheet.Cell(2, 2).Style.NumberFormat.Format),
            $"Expected no custom number format, but was '{sheet.Cell(2, 2).Style.NumberFormat.Format}'.");
        Assert.Equal(85.5m, sheet.Cell(2, 2).GetValue<decimal>());
    }


    // =========================================================
    // Helpers
    // =========================================================

    private async Task<XLWorkbook> ExportAsync(
        EvaluationRankingType type,
        string? lang)
    {
        var result = await _exportService.ExportAsync(
            new TopLowRankingFilterDto
            {
                Type = type,
                Period = EvaluationReportPeriod.Yearly,
                Year = 2025,
                Count = 5,
            },
            lang);

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);
        Assert.NotEmpty(result.Data);

        return new XLWorkbook(new MemoryStream(result.Data));
    }

    private static int FindRow(
        IXLWorksheet sheet,
        int column,
        string expected)
    {
        var lastRow = sheet.LastRowUsed()!.RowNumber();

        for (var row = 1; row <= lastRow; row++)
        {
            if (sheet.Cell(row, column).GetString() == expected)
            {
                return row;
            }
        }

        return -1;
    }


    // =========================================================
    // Fake queries - canned ranking data, no database
    // =========================================================

    private sealed class FakeTopLowQueries : ITopLowReportQueries
    {
        public Task<Result<List<TopLowRankingItemDto>>> GetRankingAsync(
            TopLowRankingFilterDto filter,
            CancellationToken ct = default)
        {
            var items = new List<TopLowRankingItemDto>
            {
                new()
                {
                    Rank = 1,
                    EmployeeId = 101,
                    EmployeeName = "Alice",
                    DepartmentId = 1,
                    DepartmentName = "Engineering",
                    DepartmentNameAr = "الهندسة",
                    Score = 85.5m,
                    Type = filter.Type,
                },
                new()
                {
                    Rank = 2,
                    EmployeeId = 102,
                    EmployeeName = "Bob",
                    DepartmentId = 1,
                    DepartmentName = "Engineering",
                    DepartmentNameAr = "الهندسة",
                    Score = 92.25m,
                    Type = filter.Type,
                },
                new()
                {
                    Rank = 3,
                    EmployeeId = 103,
                    EmployeeName = "Carol",
                    DepartmentId = 1,
                    DepartmentName = "Engineering",
                    DepartmentNameAr = "الهندسة",
                    Score = 87.3333m,
                    Type = filter.Type,
                },
            };

            return Task.FromResult(Result<List<TopLowRankingItemDto>>.Succeeded(items));
        }

        public Task<Result<string>> GetDepartmentLabelAsync(
            int? departmentId,
            bool arabic,
            CancellationToken ct = default)
        {
            var label = arabic ? "الهندسة" : "Engineering";

            return Task.FromResult(Result<string>.Succeeded(label));
        }
    }
}
