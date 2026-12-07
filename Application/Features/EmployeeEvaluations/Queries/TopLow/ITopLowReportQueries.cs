using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto.TopLow;

namespace MicroERP.Application.Features.EmployeeEvaluations.Queries.TopLow;

public interface ITopLowReportQueries
{
    // =========================================================
    // Top / Low Ranking
    // =========================================================

    Task<Result<List<TopLowRankingItemDto>>> GetRankingAsync(
        TopLowRankingFilterDto filter,
        CancellationToken ct = default);


    // =========================================================
    // Department Label (Excel summary block)
    // =========================================================

    Task<Result<string>> GetDepartmentLabelAsync(
        int? departmentId,
        bool arabic,
        CancellationToken ct = default);
}
