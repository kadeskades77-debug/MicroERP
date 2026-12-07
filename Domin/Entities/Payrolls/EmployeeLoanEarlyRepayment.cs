

using MicroERP.Domin.Common;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;

namespace MicroERP.Domin.Entities.Payrolls
{
    // =========================================================
    // G6 (AD-10/AD-21/A9): early-repayment approval record.
    //
    // Each early-repayment request has an independent identity and an
    // approval lifecycle. A request is approved AT MOST ONCE via an
    // atomic conditional claim (Status == Pending, affected-row check;
    // 0 rows => failure) executed in the same transaction as the money
    // writes (C-05). CreatedOn (BaseEntity) is the request date used by
    // the AD-20 warning/summary listing.
    // =========================================================

    public class EmployeeLoanEarlyRepayment : BaseEntity
    {
        public int EmployeeLoanId { get; set; }

        public EmployeeLoan EmployeeLoan { get; set; } = null!;


        // e - the approved early-repayment amount (positive whole integer,
        // AD-15: fractional input rejected at validation).
        public decimal Amount { get; set; }


        public EarlyRepaymentStatus Status { get; set; }


        public DateTime? ApprovedAt { get; set; }

        public string? ApprovedByUserId { get; set; }

        public ApplicationUser? ApprovedByUser { get; set; }
    }
}
