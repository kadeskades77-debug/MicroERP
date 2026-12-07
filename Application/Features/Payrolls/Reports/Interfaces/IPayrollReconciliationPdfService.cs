using MicroERP.Application.Features.Payrolls.Reports.DTOs;

namespace MicroERP.Application.Features.Payrolls.Reports.Interfaces
{
    public interface IPayrollReconciliationPdfService
    {
        Task<byte[]> GenerateAsync(
            PayrollReconciliationFilterDto filter,
            CancellationToken cancellationToken = default);
    }
}
