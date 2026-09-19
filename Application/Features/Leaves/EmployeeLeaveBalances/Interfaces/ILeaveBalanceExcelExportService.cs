using MicroERP.Application.Features.Leaves.EmployeeLeaveBalances.DTOs;

namespace MicroERP.Application.Features.Leaves.EmployeeLeaveBalances.Interfaces;

public interface ILeaveBalanceExcelExportService
{
    Task<byte[]> ExportReportAsync(
        LeaveBalanceReportFilterDto filter,
        CancellationToken cancellationToken = default);

    Task<byte[]> ExportSummaryAsync(
        LeaveBalanceReportFilterDto filter,
        CancellationToken cancellationToken = default);
}
