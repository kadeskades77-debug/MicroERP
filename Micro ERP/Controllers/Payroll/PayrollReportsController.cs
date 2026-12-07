using Micro_ERP.Filters;
using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Payrolls.DTOs;
using MicroERP.Application.Features.Payrolls.Interfaces;
using MicroERP.Application.Features.Payrolls.Reports.DTOs;
using MicroERP.Application.Features.Payrolls.Reports.Helpers;
using MicroERP.Application.Features.Payrolls.Reports.Interfaces;
using MicroERP.Application.Features.Payrolls.Reports.Queries;
using MicroERP.Domain.Audit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Micro_ERP.Controllers.Auth;

[Route("api/payroll-reports")]
[ApiController]
[Authorize(Policy = HRPermissions.Payroll.View)]
public class PayrollReportsController : ControllerBase
{
    #region Services
    private readonly IPayrollReportQueries _queries;
    private readonly IPayrollExcelExportService _excelExportService;
    private readonly IPayrollQueries _payroll;
    private readonly IEmployeePayslipPdfService _employeePayslipPdf;
    private readonly IPayrollSummaryPdfService _payrollSummaryPdfService;
    private readonly IPayrollStatisticsPdfService _payrollStatisticsPdfService;
    private readonly IPayrollDetailsPdfService _payrollDetailsPdfService;
    private readonly IEmployeePayrollHistoryPdfService _employeePayrollHistoryPdf;
    private readonly IAdjustmentPdfService _adjustmentPdf;
    private readonly IPayrollTrendPdfService _trendPdfService;
    private readonly IPayrollReconciliationPdfService _reconciliationPdfService;
    private readonly IPayrollComparisonPdfService _comparisonPdfService;
    private readonly IAttendanceDeductionPdfService _attendanceDeductionPdf;
    private readonly IBankTransferPdfService _bankTransferPdf;
    private readonly IPayrollRecordsPdfService _payrollRecordsPdf;
    private readonly IPayrollBulkPayslipPdfService _bulkPayslipPdf;
    private readonly IAuthorizationService _authorizationService;
    private readonly IAuditService _auditService;
    #endregion

    public PayrollReportsController(
        IPayrollReportQueries queries, IPayrollExcelExportService excelExportService, IPayrollQueries payroll, IEmployeePayslipPdfService employeePayslipPdf, IPayrollSummaryPdfService payrollSummaryPdfService, IPayrollStatisticsPdfService payrollStatisticsPdfService, IPayrollDetailsPdfService payrollDetailsPdfService, IEmployeePayrollHistoryPdfService employeePayrollHistoryPdf, IAdjustmentPdfService adjustmentPdf, IPayrollTrendPdfService trendPdfService, IPayrollReconciliationPdfService reconciliationPdfService, IPayrollComparisonPdfService comparisonPdfService, IAttendanceDeductionPdfService attendanceDeductionPdf, IBankTransferPdfService bankTransferPdf, IPayrollRecordsPdfService payrollRecordsPdf, IPayrollBulkPayslipPdfService bulkPayslipPdf, IAuthorizationService authorizationService, IAuditService auditService)
    {
        _queries = queries;
        _excelExportService = excelExportService;
        _payroll = payroll;
        _employeePayslipPdf = employeePayslipPdf;
        _payrollSummaryPdfService = payrollSummaryPdfService;
        _payrollStatisticsPdfService = payrollStatisticsPdfService;
        _payrollDetailsPdfService = payrollDetailsPdfService;
        _employeePayrollHistoryPdf = employeePayrollHistoryPdf;
        _adjustmentPdf = adjustmentPdf;
        _trendPdfService = trendPdfService;
        _reconciliationPdfService = reconciliationPdfService;
        _comparisonPdfService = comparisonPdfService;
        _attendanceDeductionPdf = attendanceDeductionPdf;
        _bankTransferPdf = bankTransferPdf;
        _payrollRecordsPdf = payrollRecordsPdf;
        _bulkPayslipPdf = bulkPayslipPdf;
        _authorizationService = authorizationService;
        _auditService = auditService;
    }

    // =========================================================
    // Full bank-detail access helpers
    // =========================================================

    private async Task<bool> HasPermissionAsync(
        string permission)
    {
        var result =
            await _authorizationService.AuthorizeAsync(
                User,
                permission);

        return result.Succeeded;
    }

    private async Task AuditFullBankDetailsAccessAsync(
        string action,
        string report,
        string? entityId,
        int? rowCount)
    {
        // Only the fact that full bank details were read/exported is
        // recorded. The account number and IBAN are never written here.
        await _auditService.LogAsync(
            action,
            "PayrollBankDetails",
            entityId,
            null,
            new
            {
                Report = report,
                RowCount = rowCount,
                FullBankDetails = true
            });
    }



    [HttpGet("summary")]
    public async Task<IActionResult> GetSummary(
    [FromQuery] PayrollSummaryFilterDto filter,
     CancellationToken cancellationToken)
    {
        var result =
            await _queries.GetPayrollSummaryAsync(
                filter,
                cancellationToken);


        if (!result.Success)
            return BadRequest(result);


        return Ok(result);
    }

    // =========================================================
    // Get Payroll Trend
    // =========================================================

    [HttpGet("trend")]
    public async Task<IActionResult> GetTrend(
        [FromQuery] PayrollTrendFilterDto filter,
        CancellationToken cancellationToken)
    {
        var result =
            await _queries.GetPayrollTrendAsync(
                filter,
                cancellationToken);

        if (!result.Success)
            return BadRequest(result);

        return Ok(result);
    }

    [HttpGet("details")]
    [NoStore]
    public async Task<IActionResult> GetDetails(
    [FromQuery] PayrollDetailsFilterDto filter,
    CancellationToken cancellationToken)
    {
        var includeBankDetails =
            await HasPermissionAsync(
                HRPermissions.PayrollBankDetails.View);

        var result =
            await _queries.GetPayrollDetailsAsync(
                filter,
                cancellationToken,
                includeBankDetails);

        if (!result.Success)
        {
            return BadRequest(result);
        }

        if (includeBankDetails)
        {
            await AuditFullBankDetailsAccessAsync(
                AuditActions.Read,
                "PayrollDetails",
                filter.PayrollId.ToString(),
                result.Data?.Items.Count);
        }

        return Ok(result);
    }

    [HttpGet("history")]
    public async Task<IActionResult> GetEmployeePayrollHistory(
    [FromQuery] EmployeePayrollHistoryFilterDto filter,
    CancellationToken cancellationToken)
    {
        var result = await _queries.GetEmployeePayrollHistoryAsync(
            filter,
            cancellationToken);

        if (!result.Success)
        {
            return BadRequest(result);
        }

        return Ok(result);
    }

    [HttpGet("{payrollId:int}/payslip")]
    [NoStore]
    public async Task<IActionResult> GetEmployeePayslip(
    int payrollId,
    CancellationToken cancellationToken)
    {
        var includeBankDetails =
            await HasPermissionAsync(
                HRPermissions.PayrollBankDetails.View);

        var result =
            await _queries.GetEmployeePayslipAsync(
                payrollId,
                cancellationToken,
                includeBankDetails);

        if (!result.Success)
            return BadRequest(result);

        if (includeBankDetails)
        {
            await AuditFullBankDetailsAccessAsync(
                AuditActions.Read,
                "EmployeePayslip",
                payrollId.ToString(),
                1);
        }

        return Ok(result);
    }

    [HttpGet("statistics")]
    public async Task<IActionResult> GetStatistics(
    [FromQuery] PayrollStatisticsFilterDto filter,
    CancellationToken cancellationToken)
    {
        var result =
            await _queries.GetPayrollStatisticsAsync(
                filter,
                cancellationToken);


        if (!result.Success)
            return BadRequest(result);


        return Ok(result);
    }

    [HttpGet("salary-components")]
    public async Task<IActionResult> GetSalaryComponents(
    [FromQuery] SalaryComponentReportFilterDto filter,
    CancellationToken cancellationToken)
    {
        var result =
            await _queries.GetSalaryComponentReportAsync(
                filter,
                cancellationToken);


        if (!result.Success)
            return BadRequest(result);


        return Ok(result);
    }

    [HttpGet("adjustments")]
    public async Task<IActionResult> GetAdjustments(
    [FromQuery] AdjustmentReportFilterDto filter,
    CancellationToken cancellationToken)
    {
        var result =
            await _queries.GetAdjustmentReportAsync(
                filter,
                cancellationToken);


        if (!result.Success)
            return BadRequest(result);


        return Ok(result);
    }

    [HttpGet("attendance-deductions")]
    public async Task<IActionResult> GetAttendanceDeductions(
    [FromQuery] AttendanceDeductionReportFilterDto filter,
    CancellationToken cancellationToken)
    {
        var result =
            await _queries.GetAttendanceDeductionReportAsync(
                filter,
                cancellationToken);


        if (!result.Success)
            return BadRequest(result);


        return Ok(result);
    }

    [HttpGet("bank-transfer")]
    [NoStore]
    public async Task<IActionResult> GetBankTransferReport(
    [FromQuery] BankTransferReportFilterDto filter,
    CancellationToken cancellationToken)
    {
        var includeBankDetails =
            await HasPermissionAsync(
                HRPermissions.PayrollBankDetails.View);

        var result =
            await _queries.GetBankTransferReportAsync(
                filter,
                cancellationToken,
                includeBankDetails);


        if (!result.Success)
            return BadRequest(result);

        if (includeBankDetails)
        {
            await AuditFullBankDetailsAccessAsync(
                AuditActions.Read,
                "BankTransferReport",
                filter.PayrollPeriodId.ToString(),
                result.Data?.EmployeesCount);
        }


        return Ok(result);
    }

    // =========================================================
    // Payroll Reconciliation
    // =========================================================

    [HttpGet("reconciliation")]
    public async Task<IActionResult> GetReconciliation(
    [FromQuery] PayrollReconciliationFilterDto filter,
    CancellationToken cancellationToken)
    {
        var result =
            await _queries.GetPayrollReconciliationAsync(
                filter,
                cancellationToken);

        if (!result.Success)
            return BadRequest(result);

        return Ok(result);
    }

    // =========================================================
    // Payroll Comparison
    // =========================================================

    [HttpGet("comparison")]
    public async Task<IActionResult> GetComparison(
    [FromQuery] PayrollComparisonFilterDto filter,
    CancellationToken cancellationToken)
    {
        var result =
            await _queries.GetPayrollComparisonAsync(
                filter,
                cancellationToken);

        if (!result.Success)
            return BadRequest(result);

        return Ok(result);
    }

    //======================== ExportPayroll ================

    [HttpGet("export/payroll-trend")]
    public async Task<IActionResult> ExportPayrollTrend(
    [FromQuery] PayrollTrendFilterDto filter,
    CancellationToken cancellationToken)
    {
        var file =
            await _excelExportService
                .ExportPayrollTrendAsync(
                    filter,
                    cancellationToken);

        var fileName =
            $"Payroll-Trend-{filter.Year}.xlsx";

        return File(
            file,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            fileName);
    }

    [HttpGet("export/reconciliation")]
    public async Task<IActionResult> ExportPayrollReconciliation(
    [FromQuery] PayrollReconciliationFilterDto filter,
    CancellationToken cancellationToken)
    {
        var file =
            await _excelExportService
                .ExportPayrollReconciliationAsync(
                    filter,
                    cancellationToken);

        var fileType = ".xlsx";
        var (period, fileName) =
            await PayrollReportHelper
                .GetPeriodAndFileNameAsync(
                    _payroll,
                    filter.PayrollPeriodId,
                    "Reconciliation",
                    fileType,
                    cancellationToken);

        return File(
            file,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            fileName);
    }

    [HttpGet("export/comparison")]
    public async Task<IActionResult> ExportPayrollComparison(
    [FromQuery] PayrollComparisonFilterDto filter,
    CancellationToken cancellationToken)
    {
        var file =
            await _excelExportService
                .ExportPayrollComparisonAsync(
                    filter,
                    cancellationToken);

        var fileName =
            $"Payroll-Comparison-{filter.BasePeriodId}-vs-{filter.ComparisonPeriodId}.xlsx";

        return File(
            file,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            fileName);
    }

    [HttpGet("export/payroll-summary")]
    public async Task<IActionResult> ExportPayrollSummary(
    [FromQuery] PayrollSummaryFilterDto filter,
    CancellationToken cancellationToken)
    {
        var file =
            await _excelExportService
            .ExportPayrollSummaryAsync(
                filter,
                cancellationToken);

        var fileType = ".xlsx";
        var (period, fileName) =
        await PayrollReportHelper
            .GetPeriodAndFileNameAsync(
                _payroll,
                filter.PayrollPeriodId,
                "Payroll-Summary",
                fileType,
                cancellationToken);

              return File(
           file,
           "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
           fileName);
    }

    [HttpGet("export/payroll-details")]
    [HttpGet("details/export")]
    public async Task<IActionResult> ExportPayrollDetails(
    [FromQuery] PayrollDetailsFilterDto filter,
    CancellationToken cancellationToken)
    {
        var file =
            await _excelExportService
                .ExportPayrollDetailsAsync(
                    filter,
                    cancellationToken);

        var (_, fileName) =
            await PayrollReportHelper
                .GetPayrollDetailsFileInfoAsync(
                    _queries,
                    filter.PayrollId,
                    cancellationToken);

        return File(
            file,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            fileName);
    }

    [HttpGet("export/employee-payroll-history")]
    public async Task<IActionResult> ExportEmployeePayrollHistory(
    [FromQuery] EmployeePayrollHistoryFilterDto filter,
    CancellationToken cancellationToken)
    {
        var file =
            await _excelExportService
            .ExportEmployeePayrollHistoryAsync(
                filter,
                cancellationToken);


        return File(
            file,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            "Employee-Payroll-History.xlsx");
    }

    [HttpGet("export/payroll-statistics")]
    public async Task<IActionResult> ExportPayrollStatistics(
    [FromQuery] PayrollStatisticsFilterDto filter,
    CancellationToken cancellationToken)
    {
        var file =
            await _excelExportService
            .ExportPayrollStatisticsAsync(
                filter,
                cancellationToken);

        var fileType = ".xlsx";
        var (period, fileName) =
      await PayrollReportHelper
          .GetPeriodAndFileNameAsync(
              _payroll,
              filter.PayrollPeriodId,
               "Payroll-Statistics",
               fileType,
              cancellationToken);

        return File(
     file,
     "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
     fileName);

    }

    [HttpGet("export/salary-components")]
    public async Task<IActionResult> ExportSalaryComponents(
    [FromQuery] SalaryComponentReportFilterDto filter,
    CancellationToken cancellationToken)
    {
        var file =
            await _excelExportService
            .ExportSalaryComponentReportAsync(
                filter,
                cancellationToken);
        var fileType = ".xlsx";

        var (period, fileName) =
       await PayrollReportHelper
      .GetPeriodAndFileNameAsync(
          _payroll,
          filter.PayrollPeriodId,
           "Salary-Components",
           fileType,
          cancellationToken);

        return File(
     file,
     "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
     fileName);

    }

    [HttpGet("export/attendance-deductions")]
    public async Task<IActionResult> ExportAttendanceDeductions(
    [FromQuery] AttendanceDeductionReportFilterDto filter,
    CancellationToken cancellationToken)
    {
        var file =
            await _excelExportService
            .ExportAttendanceDeductionReportAsync(
                filter,
                cancellationToken);

        var fileType = ".xlsx";
        var (period, fileName) =
 await PayrollReportHelper
     .GetPeriodAndFileNameAsync(
         _payroll,
         filter.PayrollPeriodId,
          "Attendance-Deductions",
          fileType,
         cancellationToken);

        return File(
     file,
     "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
     fileName);
    }

    [HttpGet("export/adjustments")]
    public async Task<IActionResult> ExportAdjustments(
    [FromQuery] AdjustmentReportFilterDto filter,
    CancellationToken cancellationToken)
    {
        var file =
            await _excelExportService
            .ExportAdjustmentReportAsync(
                filter,
                cancellationToken);
        var fileType = ".xlsx";

        var (period, fileName) =
  await PayrollReportHelper
      .GetPeriodAndFileNameAsync(
          _payroll,
          filter.PayrollPeriodId,
           "Adjustments",
           fileType,
          cancellationToken);

        return File(
     file,
     "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
     fileName);

    }
   
    [HttpGet("export/bank-transfer")]
    [NoStore]
    public async Task<IActionResult> ExportBankTransfer(
    [FromQuery] BankTransferReportFilterDto filter,
    CancellationToken cancellationToken)
    {
        var includeBankDetails =
            await HasPermissionAsync(
                HRPermissions.PayrollBankDetails.Export);

        var file =
            await _excelExportService
            .ExportBankTransferReportAsync(
                filter,
                cancellationToken,
                includeBankDetails);

        if (includeBankDetails)
        {
            await AuditFullBankDetailsAccessAsync(
                AuditActions.Export,
                "BankTransferExcel",
                filter.PayrollPeriodId.ToString(),
                null);
        }

        var fileType = ".xlsx";

        var (period, fileName) =
 await PayrollReportHelper
     .GetPeriodAndFileNameAsync(
         _payroll,
         filter.PayrollPeriodId,
          "Bank-Transfers",
          fileType,
         cancellationToken);

        return File(
     file,
     "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
     fileName);
    }

    [HttpGet("{payrollId:int}/payslip/pdf")]
    [NoStore]
    public async Task<IActionResult> ExportPayslipPdf(
    int payrollId,
    CancellationToken cancellationToken)
    {
        var includeBankDetails =
            await HasPermissionAsync(
                HRPermissions.PayrollBankDetails.Export);

        var file =
            await _employeePayslipPdf.GenerateAsync(
                payrollId,
                cancellationToken,
                includeBankDetails);

        if (includeBankDetails)
        {
            await AuditFullBankDetailsAccessAsync(
                AuditActions.Export,
                "EmployeePayslipPdf",
                payrollId.ToString(),
                1);
        }

        return File(
            file,
            "application/pdf",
            $"Payslip-{payrollId}.pdf");
    }

    [HttpGet("trend/pdf")]
    public async Task<IActionResult> ExportPayrollTrendPdf(
    [FromQuery] PayrollTrendFilterDto filter,
    CancellationToken cancellationToken)
    {
        var file =
            await _trendPdfService.GenerateAsync(
                filter,
                cancellationToken);

        var fileName =
            $"Payroll-Trend-{filter.Year}.pdf";

        return File(
            file,
            "application/pdf",
            fileName);
    }

    [HttpGet("reconciliation/pdf")]
    public async Task<IActionResult> ExportPayrollReconciliationPdf(
    [FromQuery] PayrollReconciliationFilterDto filter,
    CancellationToken cancellationToken)
    {
        var file =
            await _reconciliationPdfService.GenerateAsync(
                filter,
                cancellationToken);

        var fileType = ".pdf";
        var (period, fileName) =
            await PayrollReportHelper
                .GetPeriodAndFileNameAsync(
                    _payroll,
                    filter.PayrollPeriodId,
                    "Reconciliation",
                    fileType,
                    cancellationToken);

        return File(
            file,
            "application/pdf",
            fileName);
    }

    [HttpGet("comparison/pdf")]
    public async Task<IActionResult> ExportPayrollComparisonPdf(
    [FromQuery] PayrollComparisonFilterDto filter,
    CancellationToken cancellationToken)
    {
        var file =
            await _comparisonPdfService.GenerateAsync(
                filter,
                cancellationToken);

        var fileName =
            $"Payroll-Comparison-{filter.BasePeriodId}-vs-{filter.ComparisonPeriodId}.pdf";

        return File(
            file,
            "application/pdf",
            fileName);
    }

    [HttpGet("attendance-deductions/pdf")]
    public async Task<IActionResult> ExportAttendanceDeductionsPdf(
    [FromQuery] AttendanceDeductionReportFilterDto filter,
    CancellationToken cancellationToken)
    {
        var file =
            await _attendanceDeductionPdf.GenerateAsync(
                filter,
                cancellationToken);

        var fileType = ".pdf";
        var (period, fileName) =
            await PayrollReportHelper
                .GetPeriodAndFileNameAsync(
                    _payroll,
                    filter.PayrollPeriodId,
                    "Attendance-Deductions",
                    fileType,
                    cancellationToken);

        return File(
            file,
            "application/pdf",
            fileName);
    }

    [HttpGet("bank-transfer/pdf")]
    [NoStore]
    public async Task<IActionResult> ExportBankTransferPdf(
    [FromQuery] BankTransferReportFilterDto filter,
    CancellationToken cancellationToken)
    {
        var includeBankDetails =
            await HasPermissionAsync(
                HRPermissions.PayrollBankDetails.Export);

        var file =
            await _bankTransferPdf.GenerateAsync(
                filter,
                cancellationToken,
                includeBankDetails);

        if (includeBankDetails)
        {
            await AuditFullBankDetailsAccessAsync(
                AuditActions.Export,
                "BankTransferPdf",
                filter.PayrollPeriodId.ToString(),
                null);
        }

        var fileType = ".pdf";
        var (period, fileName) =
            await PayrollReportHelper
                .GetPeriodAndFileNameAsync(
                    _payroll,
                    filter.PayrollPeriodId,
                    "Bank-Transfers",
                    fileType,
                    cancellationToken);

        return File(
            file,
            "application/pdf",
            fileName);
    }

    [HttpGet("summary/pdf")]
    public async Task<IActionResult> ExportPayrollSummaryPdf(
    [FromQuery] PayrollSummaryFilterDto filter,
    CancellationToken cancellationToken)
    {
        var file =
            await _payrollSummaryPdfService.GenerateAsync(
                filter,
                cancellationToken);

        var fileName =
            $"Payroll-Summary-{DateTime.Now:yyyyMMdd}.pdf";

        return File(
            file,
            "application/pdf",
            fileName);
    }

    [HttpGet("statistics/export-pdf")]
    public async Task<IActionResult> ExportPayrollStatisticsPdf(
    [FromQuery] PayrollStatisticsFilterDto filter,
    CancellationToken cancellationToken)
    {
        var file =
            await _payrollStatisticsPdfService.GenerateAsync(
                filter,
                cancellationToken);

        return File(
            file,
            "application/pdf",
            $"PayrollStatistics_{DateTime.Now:yyyyMMdd}.pdf");
    }

    [HttpGet("details/export-pdf")]
    [NoStore]
    public async Task<IActionResult> ExportPayrollDetailsPdf(
    [FromQuery] PayrollDetailsFilterDto filter,
    CancellationToken cancellationToken)
    {
        var includeBankDetails =
            await HasPermissionAsync(
                HRPermissions.PayrollBankDetails.Export);

        var file =
            await _payrollDetailsPdfService.GenerateAsync(
                filter,
                cancellationToken,
                includeBankDetails);

        if (includeBankDetails)
        {
            await AuditFullBankDetailsAccessAsync(
                AuditActions.Export,
                "PayrollDetailsPdf",
                filter.PayrollId.ToString(),
                null);
        }

        return File(
            file,
            "application/pdf",
            $"PayrollDetails_{filter.PayrollId}.pdf");
    }

    [HttpGet("employee/History/export-pdf")]
    public async Task<IActionResult> ExportEmployeePayrollHistoryPdf(
    [FromQuery] EmployeePayrollHistoryFilterDto filter,
    CancellationToken cancellationToken)
    {
        var file =
            await _employeePayrollHistoryPdf.GenerateAsync(
                filter,
                cancellationToken);

        return File(
            file,
            "application/pdf",
            $"Employee-Payroll-History_EmployeeId={filter.EmployeeId}.pdf");
    }

    [HttpGet("exportPdf/adjustments")]
    public async Task<IActionResult> ExportAdjustmentsPdf(
   [FromQuery] AdjustmentReportFilterDto filter,
   CancellationToken cancellationToken)
    {
        var file =
          await _adjustmentPdf.GenerateAsync(
              filter,
              cancellationToken);


        var fileType = ".pdf";

        var (period, fileName) =
  await PayrollReportHelper
      .GetPeriodAndFileNameAsync(
          _payroll,
          filter.PayrollPeriodId,
           "Adjustments",
           fileType,
          cancellationToken);

        return File(
     file,
     "application/pdf",
     fileName);

    }

    [HttpGet("export/salary-records")]
    public async Task<IActionResult> ExportSalaryRecords(
    [FromQuery] PayrollFilterDto filter,
    CancellationToken cancellationToken)
    {
        var file =
            await _excelExportService
            .ExportSalaryRecordsAsync(
                filter,
                cancellationToken);

        var fileType = ".xlsx";

        var fileName = filter.PeriodId.HasValue
            ? (await PayrollReportHelper
                .GetPeriodAndFileNameAsync(
                    _payroll,
                    filter.PeriodId.Value,
                    "Salary-Records",
                    fileType,
                    cancellationToken)).FileName
            : $"Salary-Records-{DateTime.UtcNow:yyyyMMdd-HHmmss}{fileType}";

        return File(
           file,
           "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
           fileName);
    }

    [HttpGet("salary-records/pdf")]
    public async Task<IActionResult> ExportSalaryRecordsPdf(
    [FromQuery] PayrollFilterDto filter,
    CancellationToken cancellationToken)
    {
        var file =
            await _payrollRecordsPdf.GenerateAsync(
                filter,
                cancellationToken);

        var fileType = ".pdf";

        var fileName = filter.PeriodId.HasValue
            ? (await PayrollReportHelper
                .GetPeriodAndFileNameAsync(
                    _payroll,
                    filter.PeriodId.Value,
                    "Salary-Records",
                    fileType,
                    cancellationToken)).FileName
            : $"Salary-Records-{DateTime.UtcNow:yyyyMMdd-HHmmss}{fileType}";

        return File(
            file,
            "application/pdf",
            fileName);
    }

    [HttpPost("payslips/pdf/bulk")]
    public async Task<IActionResult> ExportBulkPayslipsPdf(
    BulkPayslipExportDto dto,
    CancellationToken cancellationToken)
    {
        var result =
            await _bulkPayslipPdf.GenerateAsync(
                dto,
                cancellationToken);

        if (!result.Success || result.Data == null)
        {
            return BadRequest(result);
        }

        Response.Headers["X-Bulk-Payslips-Requested"] =
            result.Data.Requested.ToString();

        Response.Headers["X-Bulk-Payslips-Exported"] =
            result.Data.Exported.ToString();

        Response.Headers["X-Bulk-Payslips-Skipped"] =
            result.Data.SkippedIds.Count.ToString();

        Response.Headers["X-Bulk-Payslips-Skipped-Ids"] =
            string.Join(",", result.Data.SkippedIds);

        return File(
            result.Data.Pdf,
            "application/pdf",
            $"Payslips-bulk-{DateTime.UtcNow:yyyyMMdd-HHmmss}.pdf");
    }

}