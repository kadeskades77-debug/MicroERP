using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Recruitment.Applications.DTOs;
using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Recruitment.Applications.Interfaces;

public interface IJobApplicationService
{
    Task<Result<JobApplicationDto>> CreateAsync(
        CreateJobApplicationDto dto,
        CancellationToken cancellationToken = default);

    Task<Result<JobApplicationDto>> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default);

    Task<Result<PagedResult<JobApplicationListDto>>> GetAllAsync(
        string? search,
        int? vacancyId,
        int? candidateId,
        ApplicationStatus? status,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<Result> UpdateAsync(
        int id,
        UpdateJobApplicationDto dto,
        CancellationToken cancellationToken = default);

    Task<Result> StartScreeningAsync(
        int id,
        CancellationToken cancellationToken = default);

    Task<Result> PassScreeningAsync(
        int id,
        ScreeningDto dto,
        CancellationToken cancellationToken = default);

    Task<Result> OnHoldScreeningAsync(
        int id,
        ScreeningDto dto,
        CancellationToken cancellationToken = default);

    Task<Result> ReturnToSubmittedAsync(
        int id,
        CancellationToken cancellationToken = default);

    Task<Result> RejectAsync(
        int id,
        RejectJobApplicationDto dto,
        CancellationToken cancellationToken = default);

    Task<Result> WithdrawAsync(
        int id,
        CancellationToken cancellationToken = default);

    Task<Result> ChangeStatusAsync(
        int id,
        ChangeStatusDto dto,
        CancellationToken cancellationToken = default);
}
