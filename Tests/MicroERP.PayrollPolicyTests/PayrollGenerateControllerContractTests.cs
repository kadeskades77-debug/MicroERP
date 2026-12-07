using System.Text.Json;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Payrolls.DTOs;
using MicroERP.Application.Features.Payrolls.Interfaces;
using MicroERP.Application.Features.Payrolls.Services;
using Micro_ERP.Controllers.Payroll;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace MicroERP.PayrollPolicyTests;

// =========================================================
// P2 - Generate endpoint HTTP contract.
//
// Approved mapping (U-7), classified by the exact deterministic
// service reason:
//   404 period not found
//   409 period closed
//   400 invalid period dates
//   409 blocking payroll statuses (Draft / Approved / Paid)
//   422 no active employees
//   400 invalid / incomplete employee payroll input (DEFAULT)
//
// A controlled Result.Failure can therefore NEVER be a 500. The
// envelope stays the existing Result shape, which the Frontend reads
// as {success, message} via getApiErrorMessage.
// =========================================================
public sealed class PayrollGenerateControllerContractTests
{
    [Theory]
    [InlineData(PayrollGenerationReasons.PeriodNotFound, 404)]
    [InlineData(PayrollGenerationReasons.PeriodClosed, 409)]
    [InlineData(PayrollGenerationReasons.InvalidDates, 400)]
    [InlineData(PayrollGenerationReasons.BlockingStatuses, 409)]
    [InlineData(PayrollGenerationReasons.NoActiveEmployees, 422)]
    [InlineData(
        "Employee '7' does not have an active primary bank account.",
        400)]
    [InlineData(
        "Payroll input is invalid or incomplete for employee '7'.",
        400)]
    [InlineData("Invalid gross salary for employee 7.", 400)]
    [InlineData("", 400)]
    public void GenerateStatusCodeFor_MapsApprovedReasons_AndNeverReturns500(
        string message,
        int expected) =>
        Assert.Equal(expected, PayrollController.GenerateStatusCodeFor(message));

    [Fact]
    public async Task Generate_ControlledFailure_ReturnsMappedStatusWithResultEnvelope()
    {
        var stub = new StubPayrollService(
            Result.Failure(PayrollGenerationReasons.PeriodClosed));
        var controller = new PayrollController(stub);

        var response = await controller.Generate(
            15,
            CancellationToken.None);

        var objectResult = Assert.IsType<ObjectResult>(response);
        Assert.Equal(409, objectResult.StatusCode);

        var result = Assert.IsType<Result>(objectResult.Value);
        Assert.False(result.Success);
        Assert.Equal(
            PayrollGenerationReasons.PeriodClosed,
            result.Message);

        // Envelope: {success, message} in camelCase, the exact shape
        // the existing Frontend error extractor consumes.
        var json = JsonSerializer.Serialize(
            objectResult.Value,
            new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            });

        Assert.Contains("\"success\":false", json);
        Assert.Contains("\"message\":", json);
        Assert.Contains(
            PayrollGenerationReasons.PeriodClosed,
            json);
    }

    [Fact]
    public async Task Generate_Success_ReturnsOkWithSameEnvelope()
    {
        var stub = new StubPayrollService(
            Result.Succeeded(
                "Payroll generation completed successfully. " +
                "Generated: 1, Skipped: 0, Replaced: 0."));
        var controller = new PayrollController(stub);

        var response = await controller.Generate(
            15,
            CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(response);
        Assert.Equal(200, okResult.StatusCode);

        var result = Assert.IsType<Result>(okResult.Value);
        Assert.True(result.Success);
    }

    // =========================================================
    // P2 Stage 2 - Draft Recovery endpoint envelope:
    // controlled failure -> 400 BadRequest, success -> 200 Ok,
    // both carrying the same Result envelope shape.
    // =========================================================

    [Fact]
    public async Task RecoverDrafts_ControlledFailure_ReturnsBadRequestWithResultEnvelope()
    {
        var stub = new StubPayrollService(
            generateResult: Result.Succeeded(),
            recoverDraftsResult: Result<int>.Failure(
                "Payroll period is closed."));
        var controller = new PayrollController(stub);

        var response = await controller.RecoverDrafts(
            15,
            CancellationToken.None);

        var badRequest = Assert.IsType<BadRequestObjectResult>(
            response);
        Assert.Equal(400, badRequest.StatusCode);

        var result = Assert.IsType<Result<int>>(badRequest.Value);
        Assert.False(result.Success);
        Assert.Equal(
            "Payroll period is closed.",
            result.Message);

        var json = JsonSerializer.Serialize(
            badRequest.Value,
            new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            });

        Assert.Contains("\"success\":false", json);
        Assert.Contains("\"message\":", json);
        Assert.Contains("Payroll period is closed.", json);
    }

    [Fact]
    public async Task RecoverDrafts_Success_ReturnsOkWithRecoveredCount()
    {
        var stub = new StubPayrollService(
            generateResult: Result.Succeeded(),
            recoverDraftsResult: Result<int>.Succeeded(
                3,
                "Payroll drafts recovered successfully. " +
                "Recovered: 3."));
        var controller = new PayrollController(stub);

        var response = await controller.RecoverDrafts(
            15,
            CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(response);
        Assert.Equal(200, okResult.StatusCode);

        var result = Assert.IsType<Result<int>>(okResult.Value);
        Assert.True(result.Success);
        Assert.Equal(3, result.Data);
    }

    // =========================================================
    // Minimal IPayrollService stub: Generate and RecoverDrafts are
    // exercised by the contract tests; every other member must
    // stay unreachable.
    // =========================================================
    private sealed class StubPayrollService : IPayrollService
    {
        private readonly Result _generateResult;

        private readonly Result<int> _recoverDraftsResult;

        public StubPayrollService(
            Result generateResult,
            Result<int>? recoverDraftsResult = null)
        {
            _generateResult = generateResult;
            _recoverDraftsResult =
                recoverDraftsResult ?? Result<int>.Succeeded(0);
        }

        public Task<Result> GeneratePayrollAsync(
            int payrollPeriodId,
            CancellationToken cancellationToken) =>
            Task.FromResult(_generateResult);

        public Task<Result<int>> RecoverDraftsAsync(
            int payrollPeriodId,
            CancellationToken cancellationToken) =>
            Task.FromResult(_recoverDraftsResult);

        public Task<Result<PayrollPeriodDto>> CreatePeriodAsync(
            CreatePayrollPeriodDto dto,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Result> UpdatePeriodAsync(
            int id,
            UpdatePayrollPeriodDto dto,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Result> DeletePeriodAsync(
            int id,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Result> ApproveAsync(
            int payrollId,
            string userId,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Result> ApprovePeriodAsync(
            int payrollPeriodId,
            string userId,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Result> RejectAsync(
            int payrollId,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Result> RejectPeriodAsync(
            int payrollPeriodId,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Result> MarkAsPaidAsync(
            int payrollId,
            string userId,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Result> MarkPeriodAsPaidAsync(
            int payrollPeriodId,
            string userId,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Result<bool>> ClosePeriodAsync(
            int periodId,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Result<bool>> ReopenPeriodAsync(
            int periodId,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
