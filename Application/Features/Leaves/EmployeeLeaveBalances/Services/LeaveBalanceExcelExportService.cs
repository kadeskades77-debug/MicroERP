using MicroERP.Application.Common.Excel.Interfaces;
using MicroERP.Application.Common.Excel.Models;
using MicroERP.Application.Features.Leaves.EmployeeLeaveBalances.DTOs;
using MicroERP.Application.Features.Leaves.EmployeeLeaveBalances.Interfaces;
using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Leaves.EmployeeLeaveBalances.Services;

public class LeaveBalanceExcelExportService
    : ILeaveBalanceExcelExportService
{
    private readonly ILeaveBalanceReportQueries _queries;
    private readonly IExcelExportService _excelExporter;

    public LeaveBalanceExcelExportService(
        ILeaveBalanceReportQueries queries,
        IExcelExportService excelExporter)
    {
        _queries = queries;
        _excelExporter = excelExporter;
    }


    // =========================================================
    // REPORT EXPORT
    // =========================================================

    public async Task<byte[]> ExportReportAsync(
        LeaveBalanceReportFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        var data =
            await _queries.GetReportAsync(
                filter,
                cancellationToken);

        if (data.Count == 0)
        {
            throw new InvalidOperationException(
                "No leave balance records found.");
        }


        // =====================================================
        // Headers
        // =====================================================

        var headers =
            new List<string>
            {
                "#",
                "Employee",
                "Department",
                "Leave Type",
                "Year",
                "Total Days",
                "Used Days",
                "Remaining Days",
                "Usage %"
            };


        // =====================================================
        // Rows
        // =====================================================

        var rows =
            new List<ExcelSheetRow>();

        var recordNumber = 1;


        // =====================================================
        // Group By Department
        // =====================================================

        var departments =
            data
                .GroupBy(x =>
                    string.IsNullOrWhiteSpace(x.Department)
                        ? "Without Department"
                        : x.Department)
                .OrderBy(x => x.Key)
                .ToList();


        foreach (var departmentGroup in departments)
        {
            var departmentName =
                departmentGroup.Key;


            // =================================================
            // Department Header
            // =================================================

            rows.Add(
                new ExcelSheetRow
                {
                    Type =
                        ExcelRowType.Department,

                    Values =
                    [
                        $"Department: {departmentName}"
                    ]
                });


            // =================================================
            // Department Statistics
            // =================================================

            var employeesCount =
                departmentGroup
                    .Select(x => x.EmployeeId)
                    .Distinct()
                    .Count();

            var totalDays =
                departmentGroup
                    .Sum(x => x.TotalDays);

            var usedDays =
                departmentGroup
                    .Sum(x => x.UsedDays);

            var remainingDays =
                departmentGroup
                    .Sum(x => x.RemainingDays);


            rows.Add(
                new ExcelSheetRow
                {
                    Type =
                        ExcelRowType.Summary,

                    Values =
                    [
                        "Employees Count",
                        employeesCount
                    ]
                });

            rows.Add(
                new ExcelSheetRow
                {
                    Type =
                        ExcelRowType.Summary,

                    Values =
                    [
                        "Total Days",
                        totalDays
                    ]
                });

            rows.Add(
                new ExcelSheetRow
                {
                    Type =
                        ExcelRowType.Summary,

                    Values =
                    [
                        "Used Days",
                        usedDays
                    ]
                });

            rows.Add(
                new ExcelSheetRow
                {
                    Type =
                        ExcelRowType.Summary,

                    Values =
                    [
                        "Remaining Days",
                        remainingDays
                    ]
                });


            // =================================================
            // Department Details
            // =================================================

            foreach (
                var balance in departmentGroup
                    .OrderBy(x => x.EmployeeName)
                    .ThenBy(x => x.LeaveType))
            {
                rows.Add(
                    new ExcelSheetRow
                    {
                        Type =
                            ExcelRowType.Data,

                        Values =
                        [
                            recordNumber++,

                            balance.EmployeeName,

                            balance.Department,

                            balance.LeaveType.ToString(),

                            balance.Year,

                            balance.TotalDays,

                            balance.UsedDays,

                            balance.RemainingDays,

                            balance.UsagePercentage
                        ]
                    });
            }
        }


        // =====================================================
        // Grand Total
        // =====================================================

        rows.Add(
            new ExcelSheetRow
            {
                Type =
                    ExcelRowType.Total,

                Values =
                [
                    "TOTAL",

                    null,
                    null,
                    null,
                    null,

                    data.Sum(x => x.TotalDays),

                    data.Sum(x => x.UsedDays),

                    data.Sum(x => x.RemainingDays),

                    null
                ]
            });


        // =====================================================
        // Excel Sheet
        // =====================================================

        var sheet =
            new ExcelSheetData
            {
                SheetName =
                    "Leave Balance Report",

                Headers =
                    headers,

                Rows =
                    rows
            };


        return _excelExporter.Export(sheet);
    }


    // =========================================================
    // SUMMARY EXPORT
    // =========================================================

    public async Task<byte[]> ExportSummaryAsync(
        LeaveBalanceReportFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        var summary =
            await _queries.GetSummaryAsync(
                filter,
                cancellationToken);


        // =====================================================
        // Headers
        // =====================================================

        var headers =
            new List<string>
            {
                "Metric",
                "Value"
            };


        // =====================================================
        // Rows
        // =====================================================

        var rows =
            new List<ExcelSheetRow>
            {
                new()
                {
                    Type =
                        ExcelRowType.Data,

                    Values =
                    [
                        "Total Employees",
                        summary.TotalEmployees
                    ]
                },

                new()
                {
                    Type =
                        ExcelRowType.Data,

                    Values =
                    [
                        "Total Balance Days",
                        summary.TotalBalanceDays
                    ]
                },

                new()
                {
                    Type =
                        ExcelRowType.Data,

                    Values =
                    [
                        "Used Days",
                        summary.UsedDays
                    ]
                },

                new()
                {
                    Type =
                        ExcelRowType.Total,

                    Values =
                    [
                        "Remaining Days",
                        summary.RemainingDays
                    ]
                }
            };


        // =====================================================
        // Top Rows (filter context)
        // =====================================================

        var topRows =
            new List<IReadOnlyList<object?>>();

        if (filter.EmployeeId.HasValue)
        {
            topRows.Add(
                [
                    "Employee ID",
                    filter.EmployeeId.Value
                ]);
        }

        if (filter.DepartmentId.HasValue)
        {
            topRows.Add(
                [
                    "Department ID",
                    filter.DepartmentId.Value
                ]);
        }

        if (filter.LeaveType.HasValue)
        {
            topRows.Add(
                [
                    "Leave Type",
                    filter.LeaveType.Value.ToString()
                ]);
        }

        if (filter.Year.HasValue)
        {
            topRows.Add(
                [
                    "Year",
                    filter.Year.Value
                ]);
        }


        // =====================================================
        // Excel Sheet
        // =====================================================

        var sheet =
            new ExcelSheetData
            {
                SheetName =
                    "Leave Balance Summary",

                TopRows =
                    topRows,

                Headers =
                    headers,

                Rows =
                    rows
            };


        return _excelExporter.Export(sheet);
    }
}
