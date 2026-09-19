using MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.DTOs;

namespace MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.Interfaces;

public interface ISpecialLeavePdfService
{
    Task<byte[]> GenerateReportAsync(
        SpecialLeaveReportFilterDto filter,
        CancellationToken cancellationToken = default);

    Task<byte[]> GenerateSummaryAsync(
        SpecialLeaveReportFilterDto filter,
        CancellationToken cancellationToken = default);
}
