using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Recruitment.Reports.DTOs;

public class VacancyReportDto
{
    public int VacancyId { get; set; }

    public string Code { get; set; } = null!;

    public string Title { get; set; } = null!;

    public string? Department { get; set; }

    public string? Position { get; set; }

    public EmploymentType EmploymentType { get; set; }

    public int NumberOfOpenings { get; set; }

    public VacancyStatus Status { get; set; }

    public DateTime? PublishedOn { get; set; }

    public DateTime? ClosedOn { get; set; }

    public DateTime? ExpiresOn { get; set; }

    public string? HiringManager { get; set; }

    public string? Recruiter { get; set; }

    public int ApplicationCount { get; set; }

    public int InterviewingCount { get; set; }

    public int OfferCount { get; set; }

    public int HiredCount { get; set; }
}
