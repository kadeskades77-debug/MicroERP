using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.EmployeeEvaluations.Queries;

public partial class EmployeeEvaluationQueries
{
    // =========================================================
    // Employee Monthly Report (Evaluation Reports - tab)
    // =========================================================

    public async Task<Result<EmployeeMonthlyReportDto>>
        GetMonthlyReportAsync(
            EmployeeEvaluationMonthlyReportFilterDto filter,
            CancellationToken ct = default)
    {
        // =========================================================
        // Validate Filter
        // =========================================================

        if (filter == null)
        {
            return Result<EmployeeMonthlyReportDto>.Failure(
                "Monthly report filter is required.");
        }

        if (filter.EmployeeId <= 0)
        {
            return Result<EmployeeMonthlyReportDto>.Failure(
                "Employee is required.");
        }

        // =========================================================
        // Validate Year / Month
        // =========================================================

        var validation =
            ValidateYearMonth(
                filter.Year,
                filter.Month);

        if (!validation.Success)
        {
            return Result<EmployeeMonthlyReportDto>.Failure(
                validation.Message);
        }

        // =========================================================
        // Closed Period Scope Guard
        // =========================================================

        var scopeError =
            await EnsureReportScopeIsClosedAsync(
                filter.Year,
                EvaluationReportPeriod.Monthly,
                filter.Month,
                null,
                null,
                ct);

        if (scopeError != null)
        {
            return Result<EmployeeMonthlyReportDto>.Failure(
                scopeError);
        }

        // =========================================================
        // Get Evaluation
        // =========================================================

        var evaluation =
            await BuildQuery()
                .Include(x => x.Employee)
                    .ThenInclude(x => x.User)

                .Include(x => x.Employee)
                    .ThenInclude(x => x.Department)

                .Include(x => x.Period)

                .Include(x => x.Items)
                    .ThenInclude(x => x.Criterion)

                .FirstOrDefaultAsync(
                    x =>
                        x.EmployeeId == filter.EmployeeId &&
                        x.Status == EmployeeEvaluationStatus.Approved &&
                        x.Period.StartDate.Year == filter.Year &&
                        x.Period.StartDate.Month == filter.Month,
                    ct);

        if (evaluation == null)
        {
            return Result<EmployeeMonthlyReportDto>
                .Succeeded(null!);
        }

        // =========================================================
        // Report
        // =========================================================

        var report =
            new EmployeeMonthlyReportDto
            {
                EmployeeName =
                    evaluation.Employee.User.FullName,

                DepartmentName =
                    evaluation.Employee.Department.NameEn,

                PeriodName =
                    evaluation.Period.Name,

                TotalScore =
                    evaluation.TotalScore,

                FinalRate =
                    evaluation.FinalRate,

                Status =
                    evaluation.Status,

                Items =
                    BuildMonthlyEvaluationItems(
                        evaluation)
            };

        // =========================================================
        // Result
        // =========================================================

        return Result<EmployeeMonthlyReportDto>
            .Succeeded(report);
    }
}
