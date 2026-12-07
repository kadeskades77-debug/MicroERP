

namespace MicroERP.Application.Features.Payrolls.Reports.DTOs
{
    public class EmployeePayrollHistoryResultDto
    {
        public List<EmployeePayrollHistoryDto> Items { get; set; }
            = new();

        public EmployeePayrollHistoryTotalsDto Totals { get; set; }
            = new();
    }
}
