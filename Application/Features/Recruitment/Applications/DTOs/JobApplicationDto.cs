using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Recruitment.Applications.DTOs;

public class JobApplicationDto
{
    public int Id { get; set; }

    public int JobVacancyId { get; set; }

    public string? VacancyTitle { get; set; }

    public int CandidateId { get; set; }

    public string? CandidateName { get; set; }

    public ApplicationStatus Status { get; set; }

    public DateTime AppliedOn { get; set; }

    public string? CoverLetter { get; set; }

    public ScreeningResult ScreeningResult { get; set; }

    public string? ScreeningNotes { get; set; }

    public string? ScreenedByUserId { get; set; }

    public DateTime? ScreenedOn { get; set; }

    public string? RejectionReason { get; set; }

    public string? RejectedByUserId { get; set; }

    public DateTime? RejectedOn { get; set; }

    public DateTime? WithdrawnOn { get; set; }

    public bool IsActive { get; set; }
}
