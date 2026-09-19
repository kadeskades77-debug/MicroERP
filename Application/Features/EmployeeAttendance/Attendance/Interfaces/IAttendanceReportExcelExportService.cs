using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs.Report;

namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.Interfaces;

public interface IAttendanceReportExcelExportService
{
    Task<Result<byte[]>> ExportAttendanceReportAsync(
        AttendanceReportFilterDto filter,
        CancellationToken cancellationToken = default);

    Task<Result<byte[]>> ExportLateReportAsync(
        LateAttendanceFilterDto filter,
        CancellationToken cancellationToken = default);

    Task<Result<byte[]>> ExportAbsentReportAsync(
        AbsentAttendanceFilterDto filter,
        CancellationToken cancellationToken = default);

    Task<Result<byte[]>> ExportTopLateEmployeesAsync(
        DateOnly? from,
        DateOnly? to,
        int top = 10,
        CancellationToken cancellationToken = default);

    Task<Result<byte[]>> ExportTopAbsentEmployeesAsync(
        DateOnly? from,
        DateOnly? to,
        int top = 10,
        CancellationToken cancellationToken = default);
}
