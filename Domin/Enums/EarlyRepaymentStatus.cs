namespace MicroERP.Domin.Enums
{
    // G6 (AD-10/AD-21): minimal approval lifecycle for early-repayment
    // requests. Each request has an independent identity and is approved
    // at most once via an atomic Pending -> Approved claim.
    public enum EarlyRepaymentStatus
    {
        Pending = 1,
        Approved = 2
    }
}
