using MicroERP.Application.Features.Payrolls.DTOs;
using MicroERP.Application.Features.Payrolls.Reports.DTOs;

namespace MicroERP.Application.Features.Payrolls.Reports.Interfaces
{
    public interface IPayrollExcelExportService
    {
        Task<byte[]> ExportSalaryRecordsAsync(
            PayrollFilterDto filter,
            CancellationToken cancellationToken = default);


        Task<byte[]> ExportPayrollSummaryAsync(
            PayrollSummaryFilterDto filter,
            CancellationToken cancellationToken = default);


        Task<byte[]> ExportPayrollDetailsAsync(
            PayrollDetailsFilterDto filter,
            CancellationToken cancellationToken = default);


        Task<byte[]> ExportEmployeePayrollHistoryAsync(
            EmployeePayrollHistoryFilterDto filter,
            CancellationToken cancellationToken = default);


        Task<byte[]> ExportPayrollStatisticsAsync(
            PayrollStatisticsFilterDto filter,
            CancellationToken cancellationToken = default);


        Task<byte[]> ExportSalaryComponentReportAsync(
            SalaryComponentReportFilterDto filter,
            CancellationToken cancellationToken = default);


        Task<byte[]> ExportAttendanceDeductionReportAsync(
            AttendanceDeductionReportFilterDto filter,
            CancellationToken cancellationToken = default);


        Task<byte[]> ExportAdjustmentReportAsync(
            AdjustmentReportFilterDto filter,
            CancellationToken cancellationToken = default);


        Task<byte[]> ExportBankTransferReportAsync(
            BankTransferReportFilterDto filter,
            CancellationToken cancellationToken = default,
            bool includeBankDetails = false);


        Task<byte[]> ExportPayrollTrendAsync(
            PayrollTrendFilterDto filter,
            CancellationToken cancellationToken = default);


        Task<byte[]> ExportPayrollReconciliationAsync(
            PayrollReconciliationFilterDto filter,
            CancellationToken cancellationToken = default);


        Task<byte[]> ExportPayrollComparisonAsync(
            PayrollComparisonFilterDto filter,
            CancellationToken cancellationToken = default);
    }
}
