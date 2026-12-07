using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Recruitment.PublicCareers.DTOs;

public class PublicJobVacancyDetailDto
{
    public int Id { get; set; }

    public string Code { get; set; } = null!;

    public string TitleAr { get; set; } = null!;

    public string TitleEn { get; set; } = null!;

    public string? DescriptionAr { get; set; }

    public string? DescriptionEn { get; set; }

    public string? Requirements { get; set; }

    public string? DepartmentName { get; set; }

    public string? PositionName { get; set; }

    public EmploymentType EmploymentType { get; set; }

    public int NumberOfOpenings { get; set; }

    public string? Location { get; set; }

    public DateTime? PublishedOn { get; set; }

    public DateTime? ExpiresOn { get; set; }
}
