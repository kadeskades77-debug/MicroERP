

using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Payrolls.Reports.DTOs
{
    public class EmployeePayrollHistoryDto
    {
        public int PayrollId { get; set; }

        public int PayrollPeriodId { get; set; }

        public int EmployeeId { get; set; }

        public string EmployeeName { get; set; } = null!;

        public string? Department { get; set; } = null!;

        public string? PositionNameAr { get; set; }

        public string? PositionNameEn { get; set; }

        public DateTime HireDate { get; set; }

        public int Year { get; set; }

        public int Month { get; set; }

        public string PeriodName { get; set; } = null!;

        public decimal GrossSalary { get; set; }

        public decimal TotalAllowances { get; set; }

        public decimal TotalOvertime { get; set; }

        public decimal TotalDeductions { get; set; }

        public decimal NetSalary { get; set; }

        public PayrollStatus Status { get; set; }

        public DateTime CreatedOn { get; set; }
    }
}
