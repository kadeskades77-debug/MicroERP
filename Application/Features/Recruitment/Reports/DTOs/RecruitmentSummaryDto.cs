namespace MicroERP.Application.Features.Recruitment.Reports.DTOs;

public class RecruitmentSummaryDto
{
    public int TotalVacancies { get; set; }

    public int PublishedVacancies { get; set; }

    public int ClosedVacancies { get; set; }

    public int TotalCandidates { get; set; }

    public int TotalApplications { get; set; }

    public int SubmittedApplications { get; set; }

    public int ScreeningApplications { get; set; }

    public int InterviewingApplications { get; set; }

    public int OfferApplications { get; set; }

    public int HiredApplications { get; set; }

    public int RejectedApplications { get; set; }

    public int WithdrawnApplications { get; set; }

    public int CancelledApplications { get; set; }

    public int TotalInterviews { get; set; }

    public int CompletedInterviews { get; set; }

    public int CancelledInterviews { get; set; }

    public int NoShowInterviews { get; set; }

    public int TotalOffers { get; set; }

    public int SentOffers { get; set; }

    public int AcceptedOffers { get; set; }

    public int RejectedOffers { get; set; }

    public int WithdrawnOffers { get; set; }

    public int ExpiredOffers { get; set; }

    public int TotalHires { get; set; }
}
