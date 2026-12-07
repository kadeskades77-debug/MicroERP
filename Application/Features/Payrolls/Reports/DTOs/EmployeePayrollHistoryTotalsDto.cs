

namespace MicroERP.Application.Features.Payrolls.Reports.DTOs
{
    public class EmployeePayrollHistoryTotalsDto
    {
        public decimal GrossSalary { get; set; }

        public decimal TotalAllowances { get; set; }

        public decimal TotalOvertime { get; set; }

        public decimal TotalDeductions { get; set; }

        public decimal NetSalary { get; set; }
    }
}
