using MicroERP.Application.Features.Payrolls.DTOs;

namespace MicroERP.Application.Features.Payrolls.Reports.Interfaces;

public interface IPayrollRecordsPdfService
{
    Task<byte[]> GenerateAsync(
        PayrollFilterDto filter,
        CancellationToken cancellationToken = default);
}
