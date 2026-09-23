using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Recruitment.JobVacancies.DTOs;

public class UpdateJobVacancyDto
{
    public string? Code { get; set; }
    public string? TitleAr { get; set; }
    public string? TitleEn { get; set; }
    public string? DescriptionAr { get; set; }
    public string? DescriptionEn { get; set; }
    public string? Requirements { get; set; }
    public int? DepartmentId { get; set; }
    public int? PositionId { get; set; }
    public EmploymentType? EmploymentType { get; set; }
    public int? NumberOfOpenings { get; set; }
    public string? Location { get; set; }
    public decimal? MinSalary { get; set; }
    public decimal? MaxSalary { get; set; }
    public int? HiringManagerEmployeeId { get; set; }
    public int? RecruiterEmployeeId { get; set; }
    public DateTime? ExpiresOn { get; set; }
    public string? Notes { get; set; }
}
