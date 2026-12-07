


namespace MicroERP.Domin.Enums
{
    public enum LoanInstallmentStatus
    {
        Pending = 1,
        Applied = 2,
        Paid = 3,
        Skipped = 4,
        Cancelled = 5,

        // G6 (AD-07): installments settled through FULL early repayment.
        // Distinct from ordinary Cancelled rows (reporting class R-cls).
        PaidEarly = 6
    }
}
