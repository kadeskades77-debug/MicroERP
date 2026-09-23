namespace MicroERP.Application.Features.Recruitment.Applications.DTOs;

public class CreateJobApplicationDto
{
    public int JobVacancyId { get; set; }
    public int CandidateId { get; set; }
    public string? CoverLetter { get; set; }
}
