using MicroERP.Application.Common.Excel.Interfaces;
using MicroERP.Application.Common.Excel.Models;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs.Report;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.Interfaces;
using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.Services;

public class AttendanceReportExcelExportService
    : IAttendanceReportExcelExportService
{
    private readonly IAttendanceReportQueries _queries;
    private readonly IExcelExportService _excelExporter;

    public AttendanceReportExcelExportService(
        IAttendanceReportQueries queries,
        IExcelExportService excelExporter)
    {
        _queries = queries;
        _excelExporter = excelExporter;
    }

    public async Task<Result<byte[]>> ExportAttendanceReportAsync(
        AttendanceReportFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var result =
                await _queries.GetAttendanceReportAsync(
                    filter,
                    cancellationToken);

            if (!result.Success || result.Data == null)
            {
                return Result<byte[]>
                    .Failure(
                        result.Message ??
                        "Failed to get attendance report.");
            }

            var rows =
                result.Data
                    .Select(CreateAttendanceReportRow)
                    .ToList();

            var sheet =
                new ExcelSheetData
                {
                    SheetName = "Attendance Report",
                    Headers = AttendanceReportHeaders,
                    Rows = rows
                };

            var file =
                _excelExporter.Export(sheet);

            return Result<byte[]>
                .Succeeded(file);
        }
        catch (Exception ex)
        {
            return Result<byte[]>
                .Failure(
                    $"Failed to export attendance report: {ex.Message}");
        }
    }

    public async Task<Result<byte[]>> ExportLateReportAsync(
        LateAttendanceFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var result =
                await _queries.GetLateReportAsync(
                    filter,
                    cancellationToken);

            if (!result.Success || result.Data == null)
            {
                return Result<byte[]>
                    .Failure(
                        result.Message ??
                        "Failed to get late report.");
            }

            var rows =
                result.Data
                    .Select(CreateLateReportRow)
                    .ToList();

            var sheet =
                new ExcelSheetData
                {
                    SheetName = "Late Attendance Report",
                    Headers = LateReportHeaders,
                    Rows = rows
                };

            var file =
                _excelExporter.Export(sheet);

            return Result<byte[]>
                .Succeeded(file);
        }
        catch (Exception ex)
        {
            return Result<byte[]>
                .Failure(
                    $"Failed to export late report: {ex.Message}");
        }
    }

    public async Task<Result<byte[]>> ExportAbsentReportAsync(
        AbsentAttendanceFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var result =
                await _queries.GetAbsentReportAsync(
                    filter,
                    cancellationToken);

            if (!result.Success || result.Data == null)
            {
                return Result<byte[]>
                    .Failure(
                        result.Message ??
                        "Failed to get absent report.");
            }

            var rows =
                result.Data
                    .Select(CreateAbsentReportRow)
                    .ToList();

            var sheet =
                new ExcelSheetData
                {
                    SheetName = "Absent Report",
                    Headers = AbsentReportHeaders,
                    Rows = rows
                };

            var file =
                _excelExporter.Export(sheet);

            return Result<byte[]>
                .Succeeded(file);
        }
        catch (Exception ex)
        {
            return Result<byte[]>
                .Failure(
                    $"Failed to export absent report: {ex.Message}");
        }
    }

    public async Task<Result<byte[]>> ExportTopLateEmployeesAsync(
        DateOnly? from,
        DateOnly? to,
        int top = 10,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var result =
                await _queries.GetTopLateEmployeesAsync(
                    from,
                    to,
                    top,
                    cancellationToken);

            if (!result.Success || result.Data == null)
            {
                return Result<byte[]>
                    .Failure(
                        result.Message ??
                        "Failed to get top late employees.");
            }

            var rows =
                result.Data
                    .Select(CreateTopLateEmployeeRow)
                    .ToList();

            var sheet =
                new ExcelSheetData
                {
                    SheetName = "Top Late Employees",
                    Headers = TopLateHeaders,
                    Rows = rows
                };

            var file =
                _excelExporter.Export(sheet);

            return Result<byte[]>
                .Succeeded(file);
        }
        catch (Exception ex)
        {
            return Result<byte[]>
                .Failure(
                    $"Failed to export top late employees: {ex.Message}");
        }
    }

    public async Task<Result<byte[]>> ExportTopAbsentEmployeesAsync(
        DateOnly? from,
        DateOnly? to,
        int top = 10,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var result =
                await _queries.GetTopAbsentEmployeesAsync(
                    from,
                    to,
                    top,
                    cancellationToken);

            if (!result.Success || result.Data == null)
            {
                return Result<byte[]>
                    .Failure(
                        result.Message ??
                        "Failed to get top absent employees.");
            }

            var rows =
                result.Data
                    .Select(CreateTopAbsentEmployeeRow)
                    .ToList();

            var sheet =
                new ExcelSheetData
                {
                    SheetName = "Top Absent Employees",
                    Headers = TopAbsentHeaders,
                    Rows = rows
                };

            var file =
                _excelExporter.Export(sheet);

            return Result<byte[]>
                .Succeeded(file);
        }
        catch (Exception ex)
        {
            return Result<byte[]>
                .Failure(
                    $"Failed to export top absent employees: {ex.Message}");
        }
    }

    //======================== Row Mappers ====================

    private static ExcelSheetRow CreateAttendanceReportRow(
        AttendanceReportDto item)
    {
        return new ExcelSheetRow
        {
            Type = ExcelRowType.Data,
            Values =
            [
                item.EmployeeId,
                item.EmployeeName,
                item.DepartmentName ?? string.Empty,
                item.WorkScheduleName ?? string.Empty,
                item.Date,
                item.Status.ToString(),
                item.ExpectedMinutes,
                item.WorkedMinutes,
                item.LateMinutes,
                item.EarlyLeaveMinutes,
                item.LostTimeMinutes,
                item.IsMissingCheckIn ? "Yes" : "No",
                item.IsMissingCheckOut ? "Yes" : "No",
                item.TransactionsCount,
                item.Notes ?? string.Empty
            ]
        };
    }

    private static ExcelSheetRow CreateLateReportRow(
        LateAttendanceReportDto item)
    {
        return new ExcelSheetRow
        {
            Type = ExcelRowType.Data,
            Values =
            [
                item.EmployeeId,
                item.EmployeeName,
                item.LateDays,
                item.TotalLateMinutes,
                item.AverageLateMinutes
            ]
        };
    }

    private static ExcelSheetRow CreateAbsentReportRow(
        AbsentAttendanceReportDto item)
    {
        return new ExcelSheetRow
        {
            Type = ExcelRowType.Data,
            Values =
            [
                item.EmployeeId,
                item.EmployeeName,
                item.AbsentDays,
                item.TotalDays,
                item.AbsencePercentage,
                item.PenaltyPoints
            ]
        };
    }

    private static ExcelSheetRow CreateTopLateEmployeeRow(
        TopLateEmployeeDto item)
    {
        return new ExcelSheetRow
        {
            Type = ExcelRowType.Data,
            Values =
            [
                item.EmployeeId,
                item.EmployeeName,
                item.DepartmentName,
                item.LateDays,
                item.TotalLateMinutes,
                item.TotalLostMinutes,
                item.AverageLateMinutes,
                item.AverageLostMinutes
            ]
        };
    }

    private static ExcelSheetRow CreateTopAbsentEmployeeRow(
        TopAbsentEmployeeDto item)
    {
        return new ExcelSheetRow
        {
            Type = ExcelRowType.Data,
            Values =
            [
                item.EmployeeId,
                item.EmployeeName,
                item.DepartmentName,
                item.AbsentDays,
                item.PenaltyPoints
            ]
        };
    }

    //======================== Headers ====================

    private static readonly IReadOnlyList<string> AttendanceReportHeaders =
    [
        "Employee ID",
        "Employee Name",
        "Department",
        "Work Schedule",
        "Date",
        "Status",
        "Expected Minutes",
        "Worked Minutes",
        "Late Minutes",
        "Early Leave Minutes",
        "Lost Time Minutes",
        "Missing Check In",
        "Missing Check Out",
        "Transactions Count",
        "Notes"
    ];

    private static readonly IReadOnlyList<string> LateReportHeaders =
    [
        "Employee ID",
        "Employee Name",
        "Late Days",
        "Total Late Minutes",
        "Average Late Minutes"
    ];

    private static readonly IReadOnlyList<string> AbsentReportHeaders =
    [
        "Employee ID",
        "Employee Name",
        "Absent Days",
        "Total Days",
        "Absence Percentage",
        "Penalty Points"
    ];

    private static readonly IReadOnlyList<string> TopLateHeaders =
    [
        "Employee ID",
        "Employee Name",
        "Department",
        "Late Days",
        "Total Late Minutes",
        "Total Lost Minutes",
        "Average Late Minutes",
        "Average Lost Minutes"
    ];

    private static readonly IReadOnlyList<string> TopAbsentHeaders =
    [
        "Employee ID",
        "Employee Name",
        "Department",
        "Absent Days",
        "Penalty Points"
    ];
}
