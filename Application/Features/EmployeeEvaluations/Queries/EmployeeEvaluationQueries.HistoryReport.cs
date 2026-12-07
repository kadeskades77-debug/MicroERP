using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.EmployeeEvaluations.Queries;

public partial class EmployeeEvaluationQueries
{
    // =========================================================
    // Report Rows - Employee History Tab
    // =========================================================

    public async Task<Result<PagedResult<HistoryReportRowDto>>>
    GetHistoryReportPagedAsync(
        EmployeeEvaluationHistoryReportFilterDto filter,
        CancellationToken ct = default)
    {
        // =========================================================
        // Validate Filter
        // =========================================================

        if (filter == null)
        {
            return Result<PagedResult<HistoryReportRowDto>>
                .Failure(
                    "Report filter is required.");
        }

        if (filter.EmployeeId <= 0)
        {
            return Result<PagedResult<HistoryReportRowDto>>
                .Failure(
                    "Employee is required.");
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
            return Result<PagedResult<HistoryReportRowDto>>
                .Failure(
                    validation.Message);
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
            return Result<PagedResult<HistoryReportRowDto>>
                .Failure(scopeError);
        }

        // =========================================================
        // Employee
        // =========================================================

        var employee =
            await GetEmployeeHeaderAsync(
                filter.EmployeeId,
                ct);

        if (employee == null)
        {
            return Result<PagedResult<HistoryReportRowDto>>
                .Failure(
                    "Employee not found.");
        }

        // =========================================================
        // Base Query
        // Approved evaluations only
        // =========================================================

        var query =
            BuildBaseQuery()
                .Where(x =>
                    x.EmployeeId == filter.EmployeeId &&
                    x.Status == EmployeeEvaluationStatus.Approved);

        // =========================================================
        // Year Filter
        // =========================================================

        query =
            ApplyYearFilter(
                query,
                filter.Year);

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
        // Build Rows
        // (shared row builder: identical rows + ordering as the
        //  Employee History Excel export)
        // =========================================================

        var rows =
            BuildEmployeeHistoryReportRows(
                evaluations,
                filter.Period,
                filter.Year)
                .Select(row =>
                    new HistoryReportRowDto
                    {
                        Year =
                            row.Year,

                        Month =
                            row.Month,

                        PeriodLabel =
                            row.PeriodLabel,

                        TotalScore =
                            row.TotalScore,

                        FinalRate =
                            row.FinalRate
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

        var pagedItems =
            rows
                .Skip(
                    (pageNumber - 1) *
                    pageSize)
                .Take(pageSize)
                .ToList();

        var pagedResult =
            new PagedResult<HistoryReportRowDto>
            {
                Items = pagedItems,
                TotalCount = totalCount,
                PageNumber = pageNumber,
                PageSize = pageSize
            };

        return Result<PagedResult<HistoryReportRowDto>>
            .Succeeded(pagedResult);
    }


    // =========================================================
    // Group Helpers
    // =========================================================

    private static int GetGroupStartMonth(
        int groupKey,
        EvaluationReportPeriod period)
    {
        return period switch
        {
            EvaluationReportPeriod.Monthly =>
                groupKey,

            EvaluationReportPeriod.Quarterly =>
                ((groupKey - 1) * 3) + 1,

            EvaluationReportPeriod.HalfYearly =>
                groupKey == 1 ? 1 : 7,

            EvaluationReportPeriod.Yearly =>
                1,

            _ =>
                1
        };
    }
}
