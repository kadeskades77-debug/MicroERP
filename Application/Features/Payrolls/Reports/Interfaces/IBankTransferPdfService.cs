using MicroERP.Application.Features.Payrolls.Reports.DTOs;

namespace MicroERP.Application.Features.Payrolls.Reports.Interfaces
{
    public interface IBankTransferPdfService
    {
        Task<byte[]> GenerateAsync(
            BankTransferReportFilterDto filter,
            CancellationToken cancellationToken = default,
            bool includeBankDetails = false);
    }
}
