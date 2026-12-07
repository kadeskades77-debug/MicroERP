namespace MicroERP.Application.Features.Recruitment.PublicCareers.DTOs;

public class PublicApplyResultDto
{
    public string ApplicationReference { get; set; } = null!;

    public string VacancyCode { get; set; } = null!;

    public string VacancyTitleEn { get; set; } = null!;

    public DateTime AppliedOn { get; set; }
}
