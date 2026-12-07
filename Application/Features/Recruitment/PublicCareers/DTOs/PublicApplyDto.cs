using Microsoft.AspNetCore.Http;

namespace MicroERP.Application.Features.Recruitment.PublicCareers.DTOs;

public class PublicApplyDto
{
    public int JobVacancyId { get; set; }

    public string FullName { get; set; } = null!;

    public string Email { get; set; } = null!;

    public string? Phone { get; set; }

    public int? YearsOfExperience { get; set; }

    public string? CoverLetter { get; set; }

    public IFormFile? CvFile { get; set; }
}
