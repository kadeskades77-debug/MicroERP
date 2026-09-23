using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Recruitment.Interviews.DTOs;

namespace MicroERP.Application.Features.Recruitment.Interviews.Interfaces;

public interface IInterviewEvaluationService
{
    Task<Result<InterviewEvaluationDto>> CreateAsync(
        CreateInterviewEvaluationDto dto,
        CancellationToken cancellationToken = default);

    Task<Result<InterviewEvaluationDto>> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default);

    Task<Result<InterviewEvaluationDto>> GetByInterviewIdAsync(
        int interviewId,
        CancellationToken cancellationToken = default);

    Task<Result> UpdateAsync(
        int id,
        UpdateInterviewEvaluationDto dto,
        CancellationToken cancellationToken = default);
}
