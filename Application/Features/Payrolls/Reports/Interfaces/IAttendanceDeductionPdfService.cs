using MicroERP.Application.Features.Payrolls.Reports.DTOs;

namespace MicroERP.Application.Features.Payrolls.Reports.Interfaces
{
    public interface IAttendanceDeductionPdfService
    {
        Task<byte[]> GenerateAsync(
            AttendanceDeductionReportFilterDto filter,
            CancellationToken cancellationToken = default);
    }
}
