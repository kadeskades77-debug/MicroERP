using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Recruitment.PublicCareers.DTOs;

public class PublicApplicationStatusDto
{
    public string ApplicationReference { get; set; } = null!;

    public string VacancyTitleEn { get; set; } = null!;

    public ApplicationStatus Status { get; set; }

    public DateTime AppliedOn { get; set; }
}
