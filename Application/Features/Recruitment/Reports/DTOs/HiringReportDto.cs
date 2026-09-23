namespace MicroERP.Application.Features.Recruitment.Reports.DTOs;

public class HiringReportDto
{
    public string CandidateName { get; set; } = null!;

    public string? VacancyTitle { get; set; }

    public string? DepartmentName { get; set; }

    public string? PositionName { get; set; }

    public int? EmployeeId { get; set; }

    public DateTime? HireDate { get; set; }

    public decimal? HireSalary { get; set; }

    public int JobApplicationId { get; set; }

    public int? OfferId { get; set; }

    public string? RecruiterName { get; set; }

    public string? HiringManagerName { get; set; }
}
