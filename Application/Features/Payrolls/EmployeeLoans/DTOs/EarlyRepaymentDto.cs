using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Payrolls.EmployeeLoans.DTOs
{
    // G6 (AD-10/AD-21): early-repayment approval record read model.
    // CreatedOn is the request date surfaced by the AD-20
    // warning/summary listing.
    public class EarlyRepaymentDto
    {
        public int Id { get; set; }

        public int EmployeeLoanId { get; set; }

        public decimal Amount { get; set; }

        public EarlyRepaymentStatus Status { get; set; }

        public DateTime CreatedOn { get; set; }

        public DateTime? ApprovedAt { get; set; }

        public string? ApprovedByUserId { get; set; }
    }
}
