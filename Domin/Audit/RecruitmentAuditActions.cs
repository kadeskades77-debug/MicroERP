namespace MicroERP.Domain.Audit;

public static class RecruitmentAuditActions
{
    public const string Publish = nameof(Publish);

    public const string Close = nameof(Close);

    public const string StartScreening = nameof(StartScreening);

    public const string PassScreening = nameof(PassScreening);

    public const string OnHoldScreening = nameof(OnHoldScreening);

    public const string ReturnToSubmitted = nameof(ReturnToSubmitted);

    public const string Withdraw = nameof(Withdraw);

    public const string ChangeStatus = nameof(ChangeStatus);

    public const string InterviewRescheduled =
        nameof(InterviewRescheduled);

    public const string InterviewCancelled =
        nameof(InterviewCancelled);

    public const string InterviewCompleted =
        nameof(InterviewCompleted);

    public const string InterviewNoShow =
        nameof(InterviewNoShow);

    public const string SendOffer = nameof(SendOffer);

    public const string AcceptOffer = nameof(AcceptOffer);

    public const string RejectOffer = nameof(RejectOffer);

    public const string WithdrawOffer =
        nameof(WithdrawOffer);

    public const string ExpireOffer = nameof(ExpireOffer);

    public const string Hire = nameof(Hire);
}
