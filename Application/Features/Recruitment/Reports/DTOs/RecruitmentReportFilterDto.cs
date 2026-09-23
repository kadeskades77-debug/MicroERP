using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Recruitment.Reports.DTOs;

public class RecruitmentReportFilterDto
{
    public DateOnly? DateFrom { get; set; }

    public DateOnly? DateTo { get; set; }

    public int? VacancyId { get; set; }

    public int? DepartmentId { get; set; }

    public int? PositionId { get; set; }

    public int? RecruiterEmployeeId { get; set; }

    public int? HiringManagerEmployeeId { get; set; }

    public int? CandidateId { get; set; }

    public CandidateSource? CandidateSource { get; set; }

    public ApplicationStatus? ApplicationStatus { get; set; }

    public InterviewStatus? InterviewStatus { get; set; }

    public OfferStatus? OfferStatus { get; set; }
}
