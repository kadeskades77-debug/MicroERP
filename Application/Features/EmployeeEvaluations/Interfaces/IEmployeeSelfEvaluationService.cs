using MicroERP.Application.Common.Models;

namespace MicroERP.Application.Features.EmployeeEvaluations.Interfaces;

public interface IEmployeeSelfEvaluationService
{
    Task<Result<EmployeeEvaluationDto>> GetMySelfEvaluationAsync(
        int periodId,
        CancellationToken ct = default);

    Task<Result<EmployeeEvaluationDto>> CreateSelfEvaluationAsync(
        CreateEmployeeEvaluationDto dto,
        CancellationToken ct = default);

    Task<Result<EmployeeEvaluationDto>> UpdateSelfEvaluationAsync(
        int id,
        UpdateEmployeeEvaluationDto dto,
        CancellationToken ct = default);

    Task<Result<bool>> SubmitSelfEvaluationAsync(
        int id,
        CancellationToken ct = default);
}
