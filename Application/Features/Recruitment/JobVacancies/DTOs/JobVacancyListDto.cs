using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Recruitment.JobVacancies.DTOs;

public class JobVacancyListDto
{
    public int Id { get; set; }
    public string Code { get; set; } = null!;
    public string TitleAr { get; set; } = null!;
    public string TitleEn { get; set; } = null!;
    public VacancyStatus Status { get; set; }
    public EmploymentType EmploymentType { get; set; }
    public int NumberOfOpenings { get; set; }
    public DateTime? ExpiresOn { get; set; }
    public string? DepartmentName { get; set; }
    public string? PositionName { get; set; }
    public bool IsActive { get; set; }
}
