using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto;
using MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto.Overview;
namespace MicroERP.Application.Features.EmployeeEvaluations.Queries;

public interface IEmployeeEvaluationQueries
{
    // =========================================================
    // Single Evaluation
    // =========================================================

    Task<Result<EmployeeEvaluationDto>> GetByIdAsync(int id,
        CancellationToken ct = default);


    // =========================================================
    // Paged Evaluations
    // =========================================================

    Task<Result<PagedResult<EmployeeEvaluationListDto>>> GetPagedAsync(
        EmployeeEvaluationFilterDto filter,
        CancellationToken ct = default);


    // =========================================================
    // Statistics Evaluations
    // =========================================================


    Task<Result<EmployeeEvaluationStatisticsDto>>
     GetStatisticsAsync(
         int year,
         int month,
         CancellationToken ct = default);

    // =========================================================
    // Employee + Year + Month
    // =========================================================

    Task<Result<EmployeeEvaluationDto>>
        GetByEmployeeAndMonthAsync(
            int employeeId,
            int year,
            int month,
            CancellationToken ct = default);

    Task<Result<EmployeeMonthlyEvaluationExcelResultDto>>
    GetEmployeeMonthlyReportAsync(
        EmployeeMonthlyEvaluationExcelFilterDto filter,
        CancellationToken ct = default);


    // =========================================================
    // EmployeeEvaluationRank
    // =========================================================

    Task<Result<List<EmployeeEvaluationRankingDto>>>
    GetRankingAsync(
        EvaluationRankingFilterDto filter,
        CancellationToken ct = default);



    // =========================================================
    // Excel
    // =========================================================

    Task<Result<List<EmployeeEvaluationExcelDto>>>
     GetForExcelAsync(
         EmployeeEvaluationExcelFilterDto filter,
         CancellationToken ct = default);

    Task<Result<EmployeeEvaluationHistoryExcelResultDto>>
    GetEmployeeHistoryForExcelAsync(
        EmployeeEvaluationHistoryExcelFilterDto filter,
        CancellationToken ct = default);

    Task<Result<DepartmentEvaluationExcelResultDto>>
    GetDepartmentForExcelAsync(
        DepartmentEvaluationExcelFilterDto filter,
        CancellationToken ct = default);


    // =========================================================
    // Report Rows (Evaluation Reports page - 4 report tabs)
    // =========================================================

    Task<Result<PagedResult<AllEmployeeReportRowDto>>>
    GetAllEmployeesReportPagedAsync(
        EmployeeEvaluationReportFilterDto filter,
        CancellationToken ct = default);

    Task<Result<PagedResult<HistoryReportRowDto>>>
    GetHistoryReportPagedAsync(
        EmployeeEvaluationHistoryReportFilterDto filter,
        CancellationToken ct = default);

    Task<Result<EmployeeMonthlyReportDto>>
    GetMonthlyReportAsync(
        EmployeeEvaluationMonthlyReportFilterDto filter,
        CancellationToken ct = default);

    Task<Result<PagedResult<DepartmentReportRowDto>>>
    GetDepartmentReportPagedAsync(
        EmployeeEvaluationDepartmentReportFilterDto filter,
        CancellationToken ct = default);

    // =========================================================
    // Overview (Employee Evaluation Overview dashboard)
    // =========================================================

    Task<Result<OverviewCoverageDto>>
    GetOverviewCoverageAsync(
        OverviewCoverageFilterDto filter,
        CancellationToken ct = default);

    Task<Result<OverviewSummaryDto>>
    GetOverviewSummaryAsync(
        OverviewSummaryFilterDto filter,
        CancellationToken cancellationToken = default);

    Task<Result<List<OverviewDistributionBucketDto>>>
    GetOverviewDistributionAsync(
        OverviewDistributionFilterDto filter,
        CancellationToken cancellationToken = default);
}