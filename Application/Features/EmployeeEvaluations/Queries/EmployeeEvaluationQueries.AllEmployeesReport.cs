using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.EmployeeEvaluations.Queries;

public partial class EmployeeEvaluationQueries
{
    // =========================================================
    // All Employees Report (Paged)
    // =========================================================

    public async Task<Result<PagedResult<AllEmployeeReportRowDto>>>
        GetAllEmployeesReportPagedAsync(
            EmployeeEvaluationReportFilterDto filter,
            CancellationToken ct = default)
    {
        // =========================================================
        // Validate Filter
        // =========================================================

        if (filter == null)
        {
            return Result<PagedResult<AllEmployeeReportRowDto>>
                .Failure(
                    "Report filter is required.");
        }

        // =========================================================
        // Validate Period
        // =========================================================

        var validation =
            ValidatePeriodFilter(
                filter.Year,
                filter.Period,
                filter.Month,
                filter.Quarter,
                filter.HalfYear);

        if (!validation.Success)
        {
            return Result<PagedResult<AllEmployeeReportRowDto>>
                .Failure(
                    validation.Message);
        }

        // =========================================================
        // Validate Status
        // =========================================================

        var statusValidation =
            ValidateStatusFilter(
                filter.Status);

        if (!statusValidation.Success)
        {
            return Result<PagedResult<AllEmployeeReportRowDto>>
                .Failure(
                    statusValidation.Message);
        }

        // =========================================================
        // Closed Period Scope Guard
        // =========================================================

        var scopeError =
            await EnsureReportScopeIsClosedAsync(
                filter.Year,
                filter.Period,
                filter.Month,
                filter.Quarter,
                filter.HalfYear,
                ct);

        if (scopeError != null)
        {
            return Result<PagedResult<AllEmployeeReportRowDto>>
                .Failure(scopeError);
        }

        // =========================================================
        // Build Query
        // =========================================================

        var query =
            BuildBaseQuery();

        // =========================================================
        // Year Filter
        // =========================================================

        query =
            ApplyYearFilter(
                query,
                filter.Year);

        // =========================================================
        // Department Filter
        // =========================================================

        query =
            ApplyDepartmentFilter(
                query,
                filter.DepartmentId);

        // =========================================================
        // Status Filter
        // =========================================================

        query =
            ApplyStatusFilter(
                query,
                filter.Status);

        // =========================================================
        // Execute Query
        // =========================================================

        var evaluations =
            await query
                .ToListAsync(ct);

        // =========================================================
        // Filter Report Period
        // =========================================================

        evaluations =
            FilterByReportPeriod(
                evaluations,
                filter.Period,
                filter.Month,
                filter.Quarter,
                filter.HalfYear);

        // =========================================================
        // Build Report Rows
        // (shared row builder: identical rows + ordering as the
        //  All Employees Excel export)
        // =========================================================

        var rows =
            BuildAllEmployeeReportRows(
                evaluations,
                filter.Period)
                .Select(row =>
                    new AllEmployeeReportRowDto
                    {
                        EmployeeId =
                            row.EmployeeId,

                        EmployeeName =
                            row.EmployeeName,

                        DepartmentName =
                            row.DepartmentName,

                        PeriodLabel =
                            row.PeriodLabel,

                        TotalScore =
                            row.TotalScore,

                        FinalRate =
                            row.FinalRate,

                        Status =
                            row.Status
                    })
                .ToList();

        // =========================================================
        // Pagination
        // =========================================================

        var totalCount =
            rows.Count;

        var pageNumber =
            NormalizePageNumber(
                filter.PageNumber);

        var pageSize =
            NormalizePageSize(
                filter.PageSize);

        var items =
            rows
                .Skip(
                    (pageNumber - 1) *
                    pageSize)
                .Take(pageSize)
                .ToList();

        // =========================================================
        // Return Result
        // =========================================================

        var pagedResult =
            new PagedResult<AllEmployeeReportRowDto>
            {
                Items = items,
                TotalCount = totalCount,
                PageNumber = pageNumber,
                PageSize = pageSize
            };

        return Result<PagedResult<AllEmployeeReportRowDto>>
            .Succeeded(pagedResult);
    }
}
