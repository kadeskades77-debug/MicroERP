using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto.TopLow;

namespace MicroERP.Application.Features.EmployeeEvaluations.Queries.TopLow;

public interface ITopLowExcelExportService
{
    // =========================================================
    // Single Sheet (Top OR Low)
    // =========================================================

    Task<Result<byte[]>> ExportAsync(
        TopLowRankingFilterDto filter,
        string? lang,
        CancellationToken ct = default);


    // =========================================================
    // Combined Workbook (Top sheet THEN Low sheet)
    // =========================================================

    Task<Result<byte[]>> ExportCombinedAsync(
        TopLowCombinedExcelFilterDto filter,
        CancellationToken ct = default);
}
