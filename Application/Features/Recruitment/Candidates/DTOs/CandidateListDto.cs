using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Recruitment.Candidates.DTOs;

public class CandidateListDto
{
    public int Id { get; set; }
    public string FullName { get; set; } = null!;
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public CandidateSource Source { get; set; }
    public string? CurrentTitle { get; set; }
    public int YearsOfExperience { get; set; }
    public bool IsActive { get; set; }
}
