

using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Payrolls.Reports.DTOs
{
    public class PayrollReconciliationResultDto
    {
        public int PeriodId { get; set; }

        public string PeriodName { get; set; } = null!;

        public PayrollPeriodStatus PeriodStatus { get; set; }

        public PayrollReconciliationSummaryDto Summary { get; set; } = null!;

        public List<PayrollReconciliationItemDto> Employees { get; set; } = [];

        public List<ReconciliationIssueDto> Issues { get; set; } = [];

        public DateTime ReconciledAt { get; set; }
    }


    public class PayrollReconciliationSummaryDto
    {
        public int TotalExpectedEmployees { get; set; }

        public int TotalPayrollRecords { get; set; }

        public int MatchedCount { get; set; }

        public int MismatchedCount { get; set; }

        public int MissingRecordsCount { get; set; }

        public int DuplicateRecordsCount { get; set; }

        public int TotalErrors { get; set; }

        public int TotalWarnings { get; set; }

        public decimal AggregateGrossSalary { get; set; }

        public decimal AggregateAllowances { get; set; }

        public decimal AggregateOvertime { get; set; }

        public decimal AggregateDeductions { get; set; }

        public decimal AggregateNetSalary { get; set; }

        public decimal AggregateBankTransferAmount { get; set; }
    }


    public class PayrollReconciliationItemDto
    {
        public int EmployeeId { get; set; }

        public string EmployeeName { get; set; } = null!;

        public string Department { get; set; } = null!;

        public int? PayrollId { get; set; }

        public PayrollStatus? PayrollStatus { get; set; }

        public decimal? GrossSalary { get; set; }

        public decimal? TotalAllowances { get; set; }

        public decimal? TotalOvertime { get; set; }

        public decimal? TotalDeductions { get; set; }

        public decimal? NetSalary { get; set; }

        public decimal? BankTransferAmount { get; set; }

        public string ReconciliationStatus { get; set; } = null!;

        public int ErrorCount { get; set; }

        public int WarningCount { get; set; }

        public PayrollArithmeticCheckDto? ArithmeticCheck { get; set; }

        public PayrollItemCheckDto? ItemCheck { get; set; }

        public BankTransferCheckDto? BankTransferCheck { get; set; }

        public AdjustmentCheckDto? AdjustmentCheck { get; set; }

        public LoanCheckDto? LoanCheck { get; set; }

        public AttendanceCheckDto? AttendanceCheck { get; set; }

        public List<ReconciliationIssueDto> Issues { get; set; } = [];
    }


    public class PayrollArithmeticCheckDto
    {
        public decimal PersistedGrossSalary { get; set; }

        public decimal PersistedTotalOvertime { get; set; }

        public decimal PersistedTotalDeductions { get; set; }

        public decimal PersistedNetSalary { get; set; }

        public decimal ExpectedNetSalary { get; set; }

        public decimal Difference { get; set; }

        public bool IsMatch { get; set; }
    }


    public class PayrollItemCheckDto
    {
        public decimal SumOfAllowanceItems { get; set; }

        public decimal PersistedTotalAllowances { get; set; }

        public decimal AllowanceDifference { get; set; }

        public decimal SumOfDeductionItems { get; set; }

        public decimal PersistedTotalDeductions { get; set; }

        public decimal DeductionDifference { get; set; }

        public decimal SumOfOvertimeItems { get; set; }

        public decimal PersistedTotalOvertime { get; set; }

        public decimal OvertimeDifference { get; set; }

        public bool AllowancesMatch { get; set; }

        public bool DeductionsMatch { get; set; }

        public bool OvertimeMatch { get; set; }
    }


    public class BankTransferCheckDto
    {
        public decimal PersistedNetSalary { get; set; }

        public decimal TransferAmount { get; set; }

        public decimal Difference { get; set; }

        public bool IsMatch { get; set; }

        public bool HasBankAccount { get; set; }
    }


    public class AdjustmentCheckDto
    {
        public int TotalAdjustments { get; set; }

        public int AppliedAdjustments { get; set; }

        public int UnappliedAdjustments { get; set; }

        public decimal TotalAdjustmentAmount { get; set; }

        public decimal AppliedAdjustmentAmount { get; set; }

        public List<AdjustmentDetailDto> UnappliedItems { get; set; } = [];
    }


    public class AdjustmentDetailDto
    {
        public int AdjustmentId { get; set; }

        public string Title { get; set; } = null!;

        public AdjustmentType Type { get; set; }

        public decimal Amount { get; set; }
    }


    public class LoanCheckDto
    {
        public int TotalActiveLoans { get; set; }

        public int PendingInstallments { get; set; }

        public int AppliedInstallments { get; set; }

        public decimal TotalPendingAmount { get; set; }

        public List<LoanInstallmentDetailDto> PendingItems { get; set; } = [];
    }


    public class LoanInstallmentDetailDto
    {
        public int LoanId { get; set; }

        public string LoanTitle { get; set; } = null!;

        public int InstallmentNumber { get; set; }

        public decimal Amount { get; set; }

        public LoanInstallmentStatus Status { get; set; }
    }


    public class AttendanceCheckDto
    {
        public int TotalAttendanceDeductionItems { get; set; }

        public decimal TotalAttendanceDeductionAmount { get; set; }

        public bool HasAttendanceData { get; set; }
    }


    public class ReconciliationIssueDto
    {
        public string Code { get; set; } = null!;

        public string Severity { get; set; } = null!;

        public string Category { get; set; } = null!;

        public string Message { get; set; } = null!;

        public int? EmployeeId { get; set; }

        public string? EmployeeName { get; set; }

        public int? PayrollId { get; set; }
    }
}
