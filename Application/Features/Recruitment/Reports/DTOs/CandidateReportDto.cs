using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Recruitment.Reports.DTOs;

public class CandidateReportDto
{
    public int CandidateId { get; set; }

    public string FullName { get; set; } = null!;

    public string? Email { get; set; }

    public string? Phone { get; set; }

    public CandidateSource Source { get; set; }

    public string? CurrentTitle { get; set; }

    public int YearsOfExperience { get; set; }

    public decimal? ExpectedSalary { get; set; }

    public int ApplicationCount { get; set; }

    public int ActiveApplicationCount { get; set; }

    public int HiredApplicationCount { get; set; }

    public int RejectedApplicationCount { get; set; }

    public ApplicationStatus? LatestApplicationStatus { get; set; }

    public DateTime CreatedOn { get; set; }
}
