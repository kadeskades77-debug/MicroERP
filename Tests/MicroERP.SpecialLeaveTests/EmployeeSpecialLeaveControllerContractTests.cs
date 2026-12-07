using System.Security.Claims;
using Micro_ERP.Controllers.EmployeeLeave;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.DTOs;
using MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace MicroERP.SpecialLeaveTests;

/// <summary>
/// Q15 HTTP failure contract (Agent 4, Option A): 400 invalid request /
/// validation, 404 missing employee/leave resource, 409 state conflicts,
/// 500 unexpected (middleware, not reachable in these unit tests). The
/// body stays the existing shared <c>Result</c> contract (Q15: reuse the
/// existing shared error contract — no new error DTO).
/// </summary>
public sealed class EmployeeSpecialLeaveControllerContractTests
{
    private const string MissingEmployee = "Employee not found";
    private const string OverlapConflict =
        "Employee already has another special leave during this period.";
    private const string GateConflict =
        "Another special leave operation for this employee is in progress. Please retry.";
    private const string InvalidType = "Invalid special leave type.";
    private const string PolicyDisabled =
        "Special leave requests are not allowed by the leave policy for this type.";
    private const string OnlyApprovedCancel = "Only approved requests can be cancelled";
    private const string EditOnStart =
        "Special leave cannot be edited on or after its start date.";
    private const string NewDateNotFuture =
        "The new start date must be in the future.";

    private sealed class FakeSpecialLeaveService : IEmployeeSpecialLeaveService
    {
        public Result<SpecialLeaveDto> CreateResult { get; set; } =
            Result<SpecialLeaveDto>.Succeeded(new SpecialLeaveDto());

        public Result<SpecialLeaveDto> CancelResult { get; set; } =
            Result<SpecialLeaveDto>.Succeeded(new SpecialLeaveDto());

        public Result<SpecialLeaveDto> UpdateResult { get; set; } =
            Result<SpecialLeaveDto>.Succeeded(new SpecialLeaveDto());

        public Task<Result<SpecialLeaveDto>> CreateAsync(
            int employeeId,
            string userId,
            CreateSpecialLeaveDto dto,
            CancellationToken cancellationToken = default,
            string? idempotencyKey = null) =>
            Task.FromResult(CreateResult);

        public Task<Result<SpecialLeaveDto>> CancelAsync(
            int id,
            string userId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(CancelResult);

        public Task<Result<SpecialLeaveDto>> UpdateAsync(
            int id,
            string userId,
            UpdateSpecialLeaveDto dto,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(UpdateResult);
    }

    private sealed class FakeSpecialLeaveQueries : IEmployeeSpecialLeaveQueries
    {
        public SpecialLeaveDto? GetByIdResult { get; set; } =
            new SpecialLeaveDto { Id = 1 };

        public Task<SpecialLeaveDto?> GetByIdAsync(
            int id,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(GetByIdResult);

        public Task<List<SpecialLeaveDto>> GetAllAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new List<SpecialLeaveDto>
            {
                new() { Id = 1 }
            });
    }

    private static (EmployeeSpecialLeavesController Controller,
        FakeSpecialLeaveService Service,
        FakeSpecialLeaveQueries Queries) CreateController(
            FakeSpecialLeaveService? service = null,
            FakeSpecialLeaveQueries? queries = null)
    {
        service ??= new FakeSpecialLeaveService();
        queries ??= new FakeSpecialLeaveQueries();

        var controller = new EmployeeSpecialLeavesController(service, queries)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(
                        new[] { new Claim(ClaimTypes.NameIdentifier, "user-1") },
                        "TestAuth"))
                }
            }
        };

        return (controller, service, queries);
    }

    private static async Task<ObjectResult> FailureStatusOf(
        Task<IActionResult> actionTask)
    {
        var action = await actionTask;
        return Assert.IsType<ObjectResult>(action);
    }

    [Fact]
    public async Task Create_MissingEmployee_MapsTo404_WithResultBody()
    {
        var (controller, service, _) = CreateController();
        service.CreateResult = Result<SpecialLeaveDto>.Failure(MissingEmployee);

        var status = await FailureStatusOf(
            controller.Create(1, new CreateSpecialLeaveDto(), default));

        Assert.Equal(404, status.StatusCode);
        var body = Assert.IsType<Result<SpecialLeaveDto>>(status.Value);
        Assert.False(body.Success);
        Assert.Equal(MissingEmployee, body.Message);
    }

    [Fact]
    public async Task Create_OverlapConflict_MapsTo409()
    {
        var (controller, service, _) = CreateController();
        service.CreateResult = Result<SpecialLeaveDto>.Failure(OverlapConflict);

        var status = await FailureStatusOf(
            controller.Create(1, new CreateSpecialLeaveDto(), default));

        Assert.Equal(409, status.StatusCode);
        Assert.Equal(
            OverlapConflict,
            Assert.IsType<Result<SpecialLeaveDto>>(status.Value).Message);
    }

    [Fact]
    public async Task Create_GateConflict_MapsTo409()
    {
        var (controller, service, _) = CreateController();
        service.CreateResult = Result<SpecialLeaveDto>.Failure(GateConflict);

        var status = await FailureStatusOf(
            controller.Create(1, new CreateSpecialLeaveDto(), default));

        Assert.Equal(409, status.StatusCode);
    }

    [Fact]
    public async Task Create_InvalidType_MapsTo400()
    {
        var (controller, service, _) = CreateController();
        service.CreateResult = Result<SpecialLeaveDto>.Failure(InvalidType);

        var status = await FailureStatusOf(
            controller.Create(1, new CreateSpecialLeaveDto(), default));

        Assert.Equal(400, status.StatusCode);
    }

    [Fact]
    public async Task Create_PolicyDisabled_MapsTo400()
    {
        var (controller, service, _) = CreateController();
        service.CreateResult = Result<SpecialLeaveDto>.Failure(PolicyDisabled);

        var status = await FailureStatusOf(
            controller.Create(1, new CreateSpecialLeaveDto(), default));

        Assert.Equal(400, status.StatusCode);
    }

    [Fact]
    public async Task Create_UnknownFailureMessage_DefaultsTo400_Never500()
    {
        var (controller, service, _) = CreateController();
        service.CreateResult =
            Result<SpecialLeaveDto>.Failure("A brand new failure message");

        var status = await FailureStatusOf(
            controller.Create(1, new CreateSpecialLeaveDto(), default));

        Assert.Equal(400, status.StatusCode);
    }

    [Fact]
    public async Task Create_Q13PrefixedMessage_MapsTo400()
    {
        var (controller, service, _) = CreateController();
        service.CreateResult = Result<SpecialLeaveDto>.Failure(
            "Leave type Marriage is a special leave type and cannot be " +
            "used through the regular leave endpoint.");

        var status = await FailureStatusOf(
            controller.Create(1, new CreateSpecialLeaveDto(), default));

        Assert.Equal(400, status.StatusCode);
    }

    [Fact]
    public async Task Create_Success_MapsTo200_WithResultBody()
    {
        var (controller, service, _) = CreateController();
        service.CreateResult =
            Result<SpecialLeaveDto>.Succeeded(new SpecialLeaveDto { Id = 7 });

        var action = await controller.Create(
            1, new CreateSpecialLeaveDto(), default);

        var ok = Assert.IsType<OkObjectResult>(action);
        var body = Assert.IsType<Result<SpecialLeaveDto>>(ok.Value);
        Assert.True(body.Success);
    }

    [Fact]
    public async Task Cancel_OnlyApprovedConflict_MapsTo409()
    {
        var (controller, service, _) = CreateController();
        service.CancelResult = Result<SpecialLeaveDto>.Failure(OnlyApprovedCancel);

        var status = await FailureStatusOf(
            controller.Cancel(1, default));

        Assert.Equal(409, status.StatusCode);
        Assert.Equal(
            OnlyApprovedCancel,
            Assert.IsType<Result<SpecialLeaveDto>>(status.Value).Message);
    }

    [Fact]
    public async Task Update_EditOnStartDate_MapsTo409()
    {
        var (controller, service, _) = CreateController();
        service.UpdateResult = Result<SpecialLeaveDto>.Failure(EditOnStart);

        var status = await FailureStatusOf(
            controller.Update(1, new UpdateSpecialLeaveDto(), default));

        Assert.Equal(409, status.StatusCode);
    }

    [Fact]
    public async Task Update_NewDateNotFuture_MapsTo400()
    {
        var (controller, service, _) = CreateController();
        service.UpdateResult = Result<SpecialLeaveDto>.Failure(NewDateNotFuture);

        var status = await FailureStatusOf(
            controller.Update(1, new UpdateSpecialLeaveDto(), default));

        Assert.Equal(400, status.StatusCode);
    }

    [Fact]
    public async Task Update_Success_MapsTo200()
    {
        var (controller, service, _) = CreateController();
        service.UpdateResult =
            Result<SpecialLeaveDto>.Succeeded(new SpecialLeaveDto { Id = 3 });

        var action = await controller.Update(
            1, new UpdateSpecialLeaveDto(), default);

        Assert.IsType<OkObjectResult>(action);
    }

    [Fact]
    public async Task GetById_Missing_MapsTo404_WithMessageBody()
    {
        var (controller, _, queries) = CreateController(
            queries: new FakeSpecialLeaveQueries { GetByIdResult = null });

        var action = await controller.GetById(99, default);

        var notFound = Assert.IsType<NotFoundObjectResult>(action);
        Assert.Equal(404, notFound.StatusCode);

        Assert.NotNull(notFound.Value);
        var messageProperty = notFound.Value!.GetType()
            .GetProperty("message");
        Assert.NotNull(messageProperty);
        Assert.Equal(
            "Special leave not found",
            messageProperty!.GetValue(notFound.Value));
    }

    [Fact]
    public async Task GetById_Found_MapsTo200()
    {
        var (controller, _, _) = CreateController();

        var action = await controller.GetById(1, default);

        Assert.IsType<OkObjectResult>(action);
    }

    [Fact]
    public async Task GetAll_MapsTo200()
    {
        var (controller, _, _) = CreateController();

        var action = await controller.GetAll(default);

        var ok = Assert.IsType<OkObjectResult>(action);
        var list = Assert.IsType<List<SpecialLeaveDto>>(ok.Value);
        Assert.Single(list);
    }
}
