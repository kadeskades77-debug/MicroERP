namespace MicroERP.Application.Features.Payrolls.Reports.Interfaces
{
    public interface IMyPayslipPdfService
    {
        Task<byte[]?> GenerateAsync(
            int employeeId,
            int payrollId,
            CancellationToken cancellationToken = default);
    }
}
