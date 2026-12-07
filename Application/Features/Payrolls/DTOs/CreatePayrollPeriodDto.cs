namespace MicroERP.Application.Features.Payrolls.DTOs
{
    public class CreatePayrollPeriodDto
    {
        public int Year { get; set; }

        public int Month { get; set; }

        public DateOnly? StartDate { get; set; }

        public DateOnly? EndDate { get; set; }
    }
}
