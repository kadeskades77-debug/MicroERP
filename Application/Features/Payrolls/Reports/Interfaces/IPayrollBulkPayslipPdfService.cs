namespace MicroERP.Application.Features.Payrolls.Reports.Interfaces
{
    using MicroERP.Application.Common.Models;
    using MicroERP.Application.Features.Payrolls.Reports.DTOs;

    public interface IPayrollBulkPayslipPdfService
    {
        Task<Result<BulkPayslipExportResultDto>> GenerateAsync(
            BulkPayslipExportDto dto,
            CancellationToken cancellationToken = default);
    }
}
