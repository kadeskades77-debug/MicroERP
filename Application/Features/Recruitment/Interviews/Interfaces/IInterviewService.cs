using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Recruitment.Interviews.DTOs;
using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Recruitment.Interviews.Interfaces;

public interface IInterviewService
{
    Task<Result<InterviewDto>> CreateAsync(
        CreateInterviewDto dto,
        CancellationToken cancellationToken = default);

    Task<Result<InterviewDto>> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default);

    Task<Result<PagedResult<InterviewListDto>>> GetAllAsync(
        string? search,
        int? jobApplicationId,
        int? interviewerEmployeeId,
        InterviewStatus? status,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<Result> UpdateAsync(
        int id,
        UpdateInterviewDto dto,
        CancellationToken cancellationToken = default);

    Task<Result> RescheduleAsync(
        int id,
        RescheduleInterviewDto dto,
        CancellationToken cancellationToken = default);

    Task<Result> CancelAsync(
        int id,
        CancelInterviewDto dto,
        CancellationToken cancellationToken = default);

    Task<Result> CompleteAsync(
        int id,
        CancellationToken cancellationToken = default);

    Task<Result> NoShowAsync(
        int id,
        NoShowInterviewDto? dto,
        CancellationToken cancellationToken = default);
}
