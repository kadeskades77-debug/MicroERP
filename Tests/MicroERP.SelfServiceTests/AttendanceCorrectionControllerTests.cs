using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.Interfaces;
using MicroERP.Domin.Enums;
using Micro_ERP.Controllers.Attendance;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace MicroERP.SelfServiceTests;

// The controller is a thin envelope over the service: success keeps the
// Result<T> body under HTTP 200, business failures keep the same body under
// HTTP 400 (matching AttendanceController.Create). These facts pin that
// contract without standing up the full pipeline.
public sealed class AttendanceCorrectionControllerTests
{
    [Fact]
    public async Task Create_Returns_Ok_With_Result_When_Service_Succeeds()
    {
        var dto = BuildDto();

        var expected = Result<AttendanceCorrectionDto>.Succeeded(
            new AttendanceCorrectionDto
            {
                Id = 42,
                AttendanceRecordId = dto.AttendanceRecordId,
                EmployeeId = 7,
                EmployeeName = "Jane Doe",
                Date = new DateOnly(2026, 12, 8),
                NewCheckIn = new TimeOnly(9, 0),
                NewCheckOut = new TimeOnly(17, 0),
                Reason = dto.Reason,
                RequestedByUserId = "creator-user",
                Status = AttendanceCorrectionStatus.Pending,
            });

        var controller = new AttendanceCorrectionController(
            new StubAttendanceCorrectionService(expected));

        var action = await controller.Create(dto, CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(action);

        Assert.Same(expected, ok.Value);
        Assert.Equal(200, ok.StatusCode);
    }

    [Fact]
    public async Task Create_Returns_BadRequest_With_Result_When_Service_Fails()
    {
        var dto = BuildDto();

        var expected = Result<AttendanceCorrectionDto>.Failure(
            "Attendance record not found");

        var controller = new AttendanceCorrectionController(
            new StubAttendanceCorrectionService(expected));

        var action = await controller.Create(dto, CancellationToken.None);

        var badRequest = Assert.IsType<BadRequestObjectResult>(action);

        Assert.Same(expected, badRequest.Value);
        Assert.Equal(400, badRequest.StatusCode);

        var body = Assert.IsType<Result<AttendanceCorrectionDto>>(
            badRequest.Value);

        Assert.False(body.Success);
        Assert.Equal("Attendance record not found", body.Message);
    }

    private static CreateAttendanceCorrectionDto BuildDto() =>
        new()
        {
            AttendanceRecordId = 3,
            NewCheckIn = new TimeOnly(9, 0),
            NewCheckOut = new TimeOnly(17, 0),
            ShiftNumber = ShiftNumber.First,
            Reason = "Correcting a missing punch.",
        };

    private sealed class StubAttendanceCorrectionService
        : IAttendanceCorrectionService
    {
        private readonly Result<AttendanceCorrectionDto> _createResult;

        public StubAttendanceCorrectionService(
            Result<AttendanceCorrectionDto> createResult)
        {
            _createResult = createResult;
        }

        public Task<Result<AttendanceCorrectionDto>> CreateAsync(
            CreateAttendanceCorrectionDto dto,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(_createResult);

        public Task<Result<bool>> ApproveAsync(
            int correctionId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Result<bool>.Failure("not used"));

        public Task<Result<bool>> RejectAsync(
            int correctionId,
            string rejectionReason,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Result<bool>.Failure("not used"));

        public Task<Result<List<AttendanceCorrectionDto>>> GetPendingAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult(
                Result<List<AttendanceCorrectionDto>>.Failure("not used"));
    }
}
