using MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.DTOs;

namespace MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.Interfaces;

public interface ISpecialLeaveExcelExportService
{
    Task<byte[]> ExportReportAsync(
        SpecialLeaveReportFilterDto filter,
        CancellationToken cancellationToken = default);

    Task<byte[]> ExportSummaryAsync(
        SpecialLeaveReportFilterDto filter,
        CancellationToken cancellationToken = default);
}
