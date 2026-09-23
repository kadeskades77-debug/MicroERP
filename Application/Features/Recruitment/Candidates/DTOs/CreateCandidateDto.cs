using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Recruitment.Candidates.DTOs;

public class CreateCandidateDto
{
    public string FullName { get; set; } = null!;
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public CandidateSource Source { get; set; } = CandidateSource.Direct;
    public string? CurrentTitle { get; set; }
    public int YearsOfExperience { get; set; }
    public decimal? ExpectedSalary { get; set; }
    public string? LinkedinUrl { get; set; }
    public string? PortfolioUrl { get; set; }
    public string? Notes { get; set; }
}
