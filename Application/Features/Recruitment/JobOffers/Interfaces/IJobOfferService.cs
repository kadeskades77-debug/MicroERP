using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Recruitment.JobOffers.DTOs;
using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Recruitment.JobOffers.Interfaces;

public interface IJobOfferService
{
    Task<Result<JobOfferDto>> CreateAsync(
        CreateJobOfferDto dto,
        CancellationToken cancellationToken = default);

    Task<Result<JobOfferDto>> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default);

    Task<Result<PagedResult<JobOfferListDto>>> GetAllAsync(
        string? search,
        int? jobApplicationId,
        OfferStatus? status,
        DateTime? fromDate,
        DateTime? toDate,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<Result> UpdateAsync(
        int id,
        UpdateJobOfferDto dto,
        CancellationToken cancellationToken = default);

    Task<Result> DeleteAsync(
        int id,
        CancellationToken cancellationToken = default);

    Task<Result> SendAsync(
        int id,
        CancellationToken cancellationToken = default);

    Task<Result> AcceptAsync(
        int id,
        OfferDecisionDto dto,
        CancellationToken cancellationToken = default);

    Task<Result> RejectAsync(
        int id,
        RejectOfferDto dto,
        CancellationToken cancellationToken = default);

    Task<Result> WithdrawAsync(
        int id,
        OfferDecisionDto dto,
        CancellationToken cancellationToken = default);
}
