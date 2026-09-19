using MicroERP.Application.Features.Leaves.EmployeeLeaveBalances.DTOs;

namespace MicroERP.Application.Features.Leaves.EmployeeLeaveBalances.Interfaces;

public interface ILeaveBalancePdfService
{
    Task<byte[]> GenerateReportAsync(
        LeaveBalanceReportFilterDto filter,
        CancellationToken cancellationToken = default);

    Task<byte[]> GenerateSummaryAsync(
        LeaveBalanceReportFilterDto filter,
        CancellationToken cancellationToken = default);
}
