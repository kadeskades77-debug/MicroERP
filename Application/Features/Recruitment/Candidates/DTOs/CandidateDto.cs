using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Recruitment.Candidates.DTOs;

public class CandidateDto
{
    public int Id { get; set; }

    public string FullName { get; set; } = null!;

    public string? Email { get; set; }

    public string? Phone { get; set; }

    public CandidateSource Source { get; set; }

    public string? CurrentTitle { get; set; }

    public int YearsOfExperience { get; set; }

    public decimal? ExpectedSalary { get; set; }

    public string? LinkedinUrl { get; set; }

    public string? PortfolioUrl { get; set; }

    public string? Notes { get; set; }

    public string? UserId { get; set; }

    public string? ResumeFileName { get; set; }

    public string? ResumeContentType { get; set; }

    public long? ResumeFileSize { get; set; }

    public bool IsActive { get; set; }
}
