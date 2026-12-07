using MicroERP.Application.Features.Payrolls.Reports.DTOs;

namespace MicroERP.Application.Features.Payrolls.Reports.Interfaces
{
    public interface IPayrollComparisonPdfService
    {
        Task<byte[]> GenerateAsync(
            PayrollComparisonFilterDto filter,
            CancellationToken cancellationToken = default);
    }
}
