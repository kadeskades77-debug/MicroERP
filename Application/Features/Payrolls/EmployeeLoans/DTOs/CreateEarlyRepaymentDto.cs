namespace MicroERP.Application.Features.Payrolls.EmployeeLoans.DTOs
{
    // G6 (AD-15): early-repayment amount e.
    // Whole positive integer only; fractional input is rejected by
    // CreateEarlyRepaymentValidator (never silently rounded).
    public class CreateEarlyRepaymentDto
    {
        public decimal Amount { get; set; }
    }
}
