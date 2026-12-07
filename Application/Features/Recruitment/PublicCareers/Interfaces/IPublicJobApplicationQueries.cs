using MicroERP.Domin.Entities.Recruitment;

namespace MicroERP.Application.Features.Recruitment.PublicCareers.Interfaces;

public interface IPublicJobApplicationQueries
{
    Task<JobVacancy?> GetVacancyAsync(
        int jobVacancyId,
        CancellationToken cancellationToken = default);

    Task<bool> EmailExistsOnCandidateAsync(
        string normalizedEmail,
        CancellationToken cancellationToken = default);

    Task<bool> ApplicationExistsByEmailForVacancyAsync(
        int jobVacancyId,
        string normalizedEmail,
        CancellationToken cancellationToken = default);
}
