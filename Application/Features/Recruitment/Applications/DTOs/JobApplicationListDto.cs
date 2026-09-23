using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Recruitment.Applications.DTOs;

public class JobApplicationListDto
{
    public int Id { get; set; }

    public int JobVacancyId { get; set; }

    public string? VacancyTitle { get; set; }

    public int CandidateId { get; set; }

    public string? CandidateName { get; set; }

    public ApplicationStatus Status { get; set; }

    public ScreeningResult ScreeningResult { get; set; }

    public DateTime AppliedOn { get; set; }

    public bool IsActive { get; set; }
}
