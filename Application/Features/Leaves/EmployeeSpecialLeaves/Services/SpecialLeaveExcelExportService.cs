using MicroERP.Application.Common.Excel.Interfaces;
using MicroERP.Application.Common.Excel.Models;
using MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.DTOs;
using MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.Interfaces;
using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.Services;

public class SpecialLeaveExcelExportService
    : ISpecialLeaveExcelExportService
{
    private readonly IEmployeeSpecialLeaveReportQueries _queries;
    private readonly IExcelExportService _excelExporter;

    public SpecialLeaveExcelExportService(
        IEmployeeSpecialLeaveReportQueries queries,
        IExcelExportService excelExporter)
    {
        _queries = queries;
        _excelExporter = excelExporter;
    }


    // =========================================================
    // REPORT EXPORT
    // =========================================================

    public async Task<byte[]> ExportReportAsync(
        SpecialLeaveReportFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        var data =
            await _queries.GetReportAsync(
                filter,
                cancellationToken);

        if (data.Count == 0)
        {
            throw new InvalidOperationException(
                "No special leave records found.");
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
                "Type",
                "Start Date",
                "End Date",
                "Total Days",
                "Status",
                "Reason",
                "Approved On"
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

            var approvedCount =
                departmentGroup
                    .Count(x =>
                        x.Status ==
                        Domin.Enums.SpecialLeaveStatus.Approved);

            var pendingCount =
                departmentGroup
                    .Count(x =>
                        x.Status ==
                        Domin.Enums.SpecialLeaveStatus.Pending);

            var rejectedCount =
                departmentGroup
                    .Count(x =>
                        x.Status ==
                        Domin.Enums.SpecialLeaveStatus.Rejected);


            // Employees Count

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


            // Total Days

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


            // Approved / Pending / Rejected

            rows.Add(
                new ExcelSheetRow
                {
                    Type =
                        ExcelRowType.Summary,

                    Values =
                    [
                        "Approved",
                        approvedCount
                    ]
                });

            rows.Add(
                new ExcelSheetRow
                {
                    Type =
                        ExcelRowType.Summary,

                    Values =
                    [
                        "Pending",
                        pendingCount
                    ]
                });

            rows.Add(
                new ExcelSheetRow
                {
                    Type =
                        ExcelRowType.Summary,

                    Values =
                    [
                        "Rejected",
                        rejectedCount
                    ]
                });


            // =================================================
            // Department Details
            // =================================================

            foreach (
                var leave in departmentGroup
                    .OrderBy(x => x.EmployeeName)
                    .ThenByDescending(x => x.StartDate))
            {
                rows.Add(
                    new ExcelSheetRow
                    {
                        Type =
                            ExcelRowType.Data,

                        Values =
                        [
                            recordNumber++,

                            leave.EmployeeName,

                            leave.Department,

                            leave.Type.ToString(),

                            leave.StartDate,
                            leave.EndDate,

                            leave.TotalDays,

                            leave.Status.ToString(),

                            leave.Reason ??
                                string.Empty,

                            leave.ApprovedOn ??
                                (object?)null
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
                    null,

                    data.Sum(x => x.TotalDays),

                    null,
                    null,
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
                    "Special Leave Report",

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
        SpecialLeaveReportFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        var summary =
            await _queries.GetSummaryAsync(
                filter,
                cancellationToken);

        var report =
            await _queries.GetReportAsync(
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
                        "Total Requests",
                        summary.TotalRequests
                    ]
                },

                new()
                {
                    Type =
                        ExcelRowType.Data,

                    Values =
                    [
                        "Approved",
                        summary.Approved
                    ]
                },

                new()
                {
                    Type =
                        ExcelRowType.Data,

                    Values =
                    [
                        "Pending",
                        summary.Pending
                    ]
                },

                new()
                {
                    Type =
                        ExcelRowType.Data,

                    Values =
                    [
                        "Rejected",
                        summary.Rejected
                    ]
                },

                new()
                {
                    Type =
                        ExcelRowType.Data,

                    Values =
                    [
                        "Cancelled",
                        summary.Cancelled
                    ]
                },

                new()
                {
                    Type =
                        ExcelRowType.Total,

                    Values =
                    [
                        "Total Days",
                        summary.TotalDays
                    ]
                }
            };


        // =====================================================
        // Top Rows (filter context)
        // =====================================================

        var topRows =
            new List<IReadOnlyList<object?>>();

        if (filter.DepartmentId.HasValue)
        {
            var group =
                report
                    .GroupBy(x => x.Department)
                    .FirstOrDefault();

            if (group != null)
            {
                topRows.Add(
                    [
                        "Department",
                        group.Key
                    ]);
            }
        }

        if (filter.EmployeeId.HasValue)
        {
            var emp =
                report
                    .FirstOrDefault(x =>
                        x.EmployeeId ==
                        filter.EmployeeId.Value);

            if (emp != null)
            {
                topRows.Add(
                    [
                        "Employee",
                        emp.EmployeeName
                    ]);
            }
        }

        if (filter.Type.HasValue)
        {
            topRows.Add(
                [
                    "Leave Type",
                    filter.Type.Value.ToString()
                ]);
        }

        if (filter.Status.HasValue)
        {
            topRows.Add(
                [
                    "Status",
                    filter.Status.Value.ToString()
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

        if (filter.FromDate.HasValue)
        {
            topRows.Add(
                [
                    "From Date",
                    filter.FromDate.Value
                ]);
        }

        if (filter.ToDate.HasValue)
        {
            topRows.Add(
                [
                    "To Date",
                    filter.ToDate.Value
                ]);
        }


        // =====================================================
        // Excel Sheet
        // =====================================================

        var sheet =
            new ExcelSheetData
            {
                SheetName =
                    "Special Leave Summary",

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
