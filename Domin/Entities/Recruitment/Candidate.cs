using MicroERP.Domin.Common;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;

namespace MicroERP.Domin.Entities.Recruitment;

public class Candidate : BaseEntity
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

    public string? UserId { get; set; }

    public string? ResumeFileName { get; set; }

    public string? ResumeStoredFileName { get; set; }

    public string? ResumeContentType { get; set; }

    public long? ResumeFileSize { get; set; }

    public ApplicationUser? ApplicationUser { get; set; }

    public ICollection<JobApplication> JobApplications { get; set; }
        = new List<JobApplication>();
}
