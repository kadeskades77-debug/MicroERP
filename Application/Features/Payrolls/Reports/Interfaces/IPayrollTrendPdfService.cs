using MicroERP.Application.Features.Payrolls.Reports.DTOs;

namespace MicroERP.Application.Features.Payrolls.Reports.Interfaces
{
    public interface IPayrollTrendPdfService
    {
        Task<byte[]> GenerateAsync(
            PayrollTrendFilterDto filter,
            CancellationToken cancellationToken = default);
    }
}
