using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.EmployeeEvaluations.Queries;

public partial class EmployeeEvaluationQueries
{
    // =========================================================
    // Department Report (Paged)
    // =========================================================

    public async Task<Result<PagedResult<DepartmentReportRowDto>>>
        GetDepartmentReportPagedAsync(
            EmployeeEvaluationDepartmentReportFilterDto filter,
            CancellationToken ct = default)
    {
        if (filter == null)
        {
            return Result<PagedResult<DepartmentReportRowDto>>.Failure(
                "Report filter is required.");
        }

        if (filter.DepartmentId <= 0)
        {
            return Result<PagedResult<DepartmentReportRowDto>>.Failure(
                "Department is required.");
        }

        var validation =
            ValidatePeriodFilter(
                filter.Year,
                filter.Period,
                filter.Month,
                filter.Quarter,
                filter.HalfYear);

        if (!validation.Success)
        {
            return Result<PagedResult<DepartmentReportRowDto>>.Failure(
                validation.Message);
        }

        var statusValidation =
            ValidateStatusFilter(
                filter.Status);

        if (!statusValidation.Success)
        {
            return Result<PagedResult<DepartmentReportRowDto>>.Failure(
                statusValidation.Message);
        }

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
            return Result<PagedResult<DepartmentReportRowDto>>.Failure(
                scopeError);
        }

        var department =
            await GetDepartmentHeaderAsync(
                filter.DepartmentId,
                ct);

        if (department == null)
        {
            return Result<PagedResult<DepartmentReportRowDto>>.Failure(
                "Department not found.");
        }

        var query =
            BuildBaseQuery()
                .Where(x =>
                    x.DepartmentId ==
                    filter.DepartmentId);

        query =
            ApplyYearFilter(
                query,
                filter.Year);

        query =
            ApplyStatusFilter(
                query,
                filter.Status);

        var evaluations =
            await query
                .ToListAsync(ct);

        evaluations =
            FilterByReportPeriod(
                evaluations,
                filter.Period,
                filter.Month,
                filter.Quarter,
                filter.HalfYear);

        var rows =
            BuildDepartmentReportRows(
                evaluations,
                filter.Period)
                .Select(row =>
                    new DepartmentReportRowDto
                    {
                        EmployeeId =
                            row.EmployeeId,

                        EmployeeName =
                            row.EmployeeName,

                        TotalScore =
                            row.TotalScore,

                        FinalRate =
                            row.FinalRate,

                        Status =
                            row.Status
                    })
                .ToList();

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

        var pagedResult =
            new PagedResult<DepartmentReportRowDto>
            {
                Items = items,
                TotalCount = rows.Count,
                PageNumber = pageNumber,
                PageSize = pageSize
            };

        return Result<PagedResult<DepartmentReportRowDto>>
            .Succeeded(pagedResult);
    }
}
