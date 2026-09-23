namespace MicroERP.Application.Features.Recruitment.BackgroundJobs;

public interface IRecruitmentExpirationService
{
    Task ExpireDueVacanciesAsync(
        CancellationToken cancellationToken = default);

    Task ExpireDueOffersAsync(
        CancellationToken cancellationToken = default);
}
