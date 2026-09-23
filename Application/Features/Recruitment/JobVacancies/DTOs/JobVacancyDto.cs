using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Recruitment.JobVacancies.DTOs;

public class JobVacancyDto
{
    public int Id { get; set; }

    public string Code { get; set; } = null!;

    public string TitleAr { get; set; } = null!;

    public string TitleEn { get; set; } = null!;

    public string? DescriptionAr { get; set; }

    public string? DescriptionEn { get; set; }

    public string? Requirements { get; set; }

    public int DepartmentId { get; set; }

    public string? DepartmentName { get; set; }

    public int PositionId { get; set; }

    public string? PositionName { get; set; }

    public EmploymentType EmploymentType { get; set; }

    public int NumberOfOpenings { get; set; }

    public string? Location { get; set; }

    public decimal? MinSalary { get; set; }

    public decimal? MaxSalary { get; set; }

    public int? HiringManagerEmployeeId { get; set; }

    public int? RecruiterEmployeeId { get; set; }

    public VacancyStatus Status { get; set; }

    public DateTime? PublishedOn { get; set; }

    public DateTime? ClosedOn { get; set; }

    public DateTime? ExpiresOn { get; set; }

    public string? RejectionNotes { get; set; }

    public string? Notes { get; set; }

    public bool IsActive { get; set; }
}
