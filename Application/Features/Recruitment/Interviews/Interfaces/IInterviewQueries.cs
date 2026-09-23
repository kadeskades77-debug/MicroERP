using MicroERP.Application.Common.Models;
using MicroERP.Domin.Entities.Recruitment;
using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Recruitment.Interviews.Interfaces;

public interface IInterviewQueries
{
    Task<Interview?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default);

    Task<PagedResult<Interview>> GetPagedAsync(
        string? search,
        int? jobApplicationId,
        int? interviewerEmployeeId,
        InterviewStatus? status,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<JobApplication?> GetApplicationByIdAsync(
        int jobApplicationId,
        CancellationToken cancellationToken = default);

    Task<bool> IsActiveEmployeeAsync(
        int employeeId,
        CancellationToken cancellationToken = default);

    Task<bool> EvaluationExistsAsync(
        int interviewId,
        CancellationToken cancellationToken = default);

    Task<InterviewEvaluation?> GetEvaluationByIdAsync(
        int id,
        CancellationToken cancellationToken = default);

    Task<InterviewEvaluation?> GetEvaluationByInterviewIdAsync(
        int interviewId,
        CancellationToken cancellationToken = default);
}
