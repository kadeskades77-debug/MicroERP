using MicroERP.Application.Common.Models;
using MicroERP.Domin.Entities.Recruitment;
using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Recruitment.JobOffers.Interfaces;

public interface IJobOfferQueries
{
    Task<JobOffer?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default);

    Task<PagedResult<JobOffer>> GetPagedAsync(
        string? search,
        int? jobApplicationId,
        OfferStatus? status,
        DateTime? fromDate,
        DateTime? toDate,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<JobApplication?> GetApplicationAsync(
        int jobApplicationId,
        CancellationToken cancellationToken = default);

    Task<bool> HasActiveOfferAsync(
        int jobApplicationId,
        CancellationToken cancellationToken = default);

    Task<InterviewRecommendation?> GetLatestRecommendationAsync(
        int jobApplicationId,
        CancellationToken cancellationToken = default);
}
