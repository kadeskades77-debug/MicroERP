using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Payrolls.DTOs
{
    public class MyPayslipListItemDto
    {
        public int PayrollId { get; set; }

        public int Year { get; set; }

        public int Month { get; set; }

        public DateOnly StartDate { get; set; }

        public DateOnly EndDate { get; set; }

        public decimal GrossSalary { get; set; }

        public decimal NetSalary { get; set; }

        public PayrollStatus Status { get; set; }

        public DateTime? PaidOn { get; set; }
    }
}
