using Micro_ERP.Controllers.EmployeeEvaluations;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeEvaluations;
using MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto;
using MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto.Overview;
using MicroERP.Application.Features.EmployeeEvaluations.Queries;
using Microsoft.AspNetCore.Mvc;
using System.Reflection;
using Xunit;

namespace MicroERP.SelfServiceTests;

// =========================================================
// Window 3.6 integration tests - Summary & Distribution
// Wiring proof for the two Overview read endpoints added in
// W3.6: the controller actions delegate the exact filter
// instance + CancellationToken to IEmployeeEvaluationQueries,
// and every outcome (success OR failure) is returned through
// the established HTTP 200 Ok(Result<T>) wrapper. Reflection
// pins confirm both methods are declared on the interface and
// both filter parameters bind from the query string. No
// controller/endpoint code outside this W3.6 scope is
// exercised or changed.
// =========================================================
public sealed class EmployeeEvaluationOverviewSummaryDistributionIntegrationTests
{
    // ---------------------------------------------------------
    // Interface contract pins
    // ---------------------------------------------------------

    [Fact]
    public void Interface_DeclaresSummaryAndDistributionMethods()
    {
        var interfaceType = typeof(IEmployeeEvaluationQueries);

        var summary = interfaceType.GetMethod(
            "GetOverviewSummaryAsync");

        var distribution = interfaceType.GetMethod(
            "GetOverviewDistributionAsync");

        Assert.NotNull(summary);
        Assert.NotNull(distribution);
    }

    // ---------------------------------------------------------
    // Summary delegation + Ok(Result<T>) wrapper
    // ---------------------------------------------------------

    [Fact]
    public async Task GetOverviewSummary_DelegatesFilterAndToken_AndReturnsOkResultWrapper()
    {
        var success =
            Result<OverviewSummaryDto>
                .Succeeded(
                    new OverviewSummaryDto());

        var queries = new RecordingOverviewQueries
        {
            SummaryResult = success
        };

        var controller =
            new EmployeeEvaluationOverviewController(queries);

        var filter = new OverviewSummaryFilterDto
        {
            Year = 2026,
            Month = 10
        };

        using var cts = new CancellationTokenSource();
        var ct = cts.Token;

        var actionResult =
            await controller.GetOverviewSummary(
                filter,
                ct);

        var ok = Assert.IsType<OkObjectResult>(
            actionResult.Result);

        Assert.Same(success, ok.Value);

        Assert.Same(filter, queries.LastSummaryFilter);
        Assert.Equal(ct, queries.LastSummaryCt);

        var parameter = controller.GetType()
            .GetMethod("GetOverviewSummary")!
            .GetParameters()[0];

        Assert.NotNull(
            parameter.GetCustomAttribute<FromQueryAttribute>());
    }

    [Fact]
    public async Task GetOverviewSummary_FailureResult_StillReturnsOkResultWrapper()
    {
        // The Overview contract pins every outcome through the
        // HTTP 200 Result<T> wrapper - failures travel in the
        // body, never as HTTP 4xx/5xx from this controller.
        var failure =
            Result<OverviewSummaryDto>
                .Failure(
                    "Report filter is required.");

        var queries = new RecordingOverviewQueries
        {
            SummaryResult = failure
        };

        var controller =
            new EmployeeEvaluationOverviewController(queries);

        var actionResult =
            await controller.GetOverviewSummary(
                new OverviewSummaryFilterDto(),
                CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(
            actionResult.Result);

        Assert.Same(failure, ok.Value);
        Assert.False(failure.Success);
        Assert.Equal(
            "Report filter is required.",
            failure.Message);
    }

    // ---------------------------------------------------------
    // Distribution delegation + Ok(Result<T>) wrapper
    // ---------------------------------------------------------

    [Fact]
    public async Task GetOverviewDistribution_DelegatesFilterAndToken_AndReturnsOkResultWrapper()
    {
        var success =
            Result<List<OverviewDistributionBucketDto>>
                .Succeeded(
                    new List<OverviewDistributionBucketDto>());

        var queries = new RecordingOverviewQueries
        {
            DistributionResult = success
        };

        var controller =
            new EmployeeEvaluationOverviewController(queries);

        var filter = new OverviewDistributionFilterDto
        {
            Year = 2026,
            Month = 10
        };

        using var cts = new CancellationTokenSource();
        var ct = cts.Token;

        var actionResult =
            await controller.GetOverviewDistribution(
                filter,
                ct);

        var ok = Assert.IsType<OkObjectResult>(
            actionResult.Result);

        Assert.Same(success, ok.Value);

        Assert.Same(filter, queries.LastDistributionFilter);
        Assert.Equal(ct, queries.LastDistributionCt);

        var parameter = controller.GetType()
            .GetMethod("GetOverviewDistribution")!
            .GetParameters()[0];

        Assert.NotNull(
            parameter.GetCustomAttribute<FromQueryAttribute>());
    }

    // ---------------------------------------------------------
    // Recording stub - only the two W3.6 methods are ever
    // invoked by the tested actions; every other interface
    // member is out of scope for this window.
    // ---------------------------------------------------------

    private sealed class RecordingOverviewQueries
        : IEmployeeEvaluationQueries
    {
        public Result<OverviewSummaryDto>? SummaryResult { get; set; }

        public OverviewSummaryFilterDto? LastSummaryFilter { get; private set; }

        public CancellationToken LastSummaryCt { get; private set; }

        public Result<List<OverviewDistributionBucketDto>>? DistributionResult { get; set; }

        public OverviewDistributionFilterDto? LastDistributionFilter { get; private set; }

        public CancellationToken LastDistributionCt { get; private set; }

        public Task<Result<OverviewSummaryDto>> GetOverviewSummaryAsync(
            OverviewSummaryFilterDto filter,
            CancellationToken cancellationToken = default)
        {
            LastSummaryFilter = filter;
            LastSummaryCt = cancellationToken;

            return Task.FromResult(SummaryResult!);
        }

        public Task<Result<List<OverviewDistributionBucketDto>>> GetOverviewDistributionAsync(
            OverviewDistributionFilterDto filter,
            CancellationToken cancellationToken = default)
        {
            LastDistributionFilter = filter;
            LastDistributionCt = cancellationToken;

            return Task.FromResult(DistributionResult!);
        }

        public Task<Result<OverviewCoverageDto>> GetOverviewCoverageAsync(
            OverviewCoverageFilterDto filter,
            CancellationToken ct = default)
            => throw new NotSupportedException(
                "Not exercised by the W3.6 integration tests.");

        public Task<Result<EmployeeEvaluationDto>> GetByIdAsync(
            int id,
            CancellationToken ct = default)
            => throw new NotSupportedException(
                "Not exercised by the W3.6 integration tests.");

        public Task<Result<PagedResult<EmployeeEvaluationListDto>>> GetPagedAsync(
            EmployeeEvaluationFilterDto filter,
            CancellationToken ct = default)
            => throw new NotSupportedException(
                "Not exercised by the W3.6 integration tests.");

        public Task<Result<EmployeeEvaluationStatisticsDto>> GetStatisticsAsync(
            int year,
            int month,
            CancellationToken ct = default)
            => throw new NotSupportedException(
                "Not exercised by the W3.6 integration tests.");

        public Task<Result<EmployeeEvaluationDto>> GetByEmployeeAndMonthAsync(
            int employeeId,
            int year,
            int month,
            CancellationToken ct = default)
            => throw new NotSupportedException(
                "Not exercised by the W3.6 integration tests.");

        public Task<Result<EmployeeMonthlyEvaluationExcelResultDto>> GetEmployeeMonthlyReportAsync(
            EmployeeMonthlyEvaluationExcelFilterDto filter,
            CancellationToken ct = default)
            => throw new NotSupportedException(
                "Not exercised by the W3.6 integration tests.");

        public Task<Result<List<EmployeeEvaluationRankingDto>>> GetRankingAsync(
            EvaluationRankingFilterDto filter,
            CancellationToken ct = default)
            => throw new NotSupportedException(
                "Not exercised by the W3.6 integration tests.");

        public Task<Result<List<EmployeeEvaluationExcelDto>>> GetForExcelAsync(
            EmployeeEvaluationExcelFilterDto filter,
            CancellationToken ct = default)
            => throw new NotSupportedException(
                "Not exercised by the W3.6 integration tests.");

        public Task<Result<EmployeeEvaluationHistoryExcelResultDto>> GetEmployeeHistoryForExcelAsync(
            EmployeeEvaluationHistoryExcelFilterDto filter,
            CancellationToken ct = default)
            => throw new NotSupportedException(
                "Not exercised by the W3.6 integration tests.");

        public Task<Result<DepartmentEvaluationExcelResultDto>> GetDepartmentForExcelAsync(
            DepartmentEvaluationExcelFilterDto filter,
            CancellationToken ct = default)
            => throw new NotSupportedException(
                "Not exercised by the W3.6 integration tests.");

        public Task<Result<PagedResult<AllEmployeeReportRowDto>>> GetAllEmployeesReportPagedAsync(
            EmployeeEvaluationReportFilterDto filter,
            CancellationToken ct = default)
            => throw new NotSupportedException(
                "Not exercised by the W3.6 integration tests.");

        public Task<Result<PagedResult<HistoryReportRowDto>>> GetHistoryReportPagedAsync(
            EmployeeEvaluationHistoryReportFilterDto filter,
            CancellationToken ct = default)
            => throw new NotSupportedException(
                "Not exercised by the W3.6 integration tests.");

        public Task<Result<EmployeeMonthlyReportDto>> GetMonthlyReportAsync(
            EmployeeEvaluationMonthlyReportFilterDto filter,
            CancellationToken ct = default)
            => throw new NotSupportedException(
                "Not exercised by the W3.6 integration tests.");

        public Task<Result<PagedResult<DepartmentReportRowDto>>> GetDepartmentReportPagedAsync(
            EmployeeEvaluationDepartmentReportFilterDto filter,
            CancellationToken ct = default)
            => throw new NotSupportedException(
                "Not exercised by the W3.6 integration tests.");
    }
}
