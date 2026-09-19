using FluentValidation;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs;

namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.Validators;

public class CreateAttendanceLogDtoValidator
    : AbstractValidator<CreateAttendanceLogDto>
{
    public CreateAttendanceLogDtoValidator()
    {
        RuleFor(x => x.AttendanceDeviceId)
            .GreaterThan(0);

        RuleFor(x => x.DeviceEmployeeId)
            .NotEmpty()
            .MaximumLength(50);

        RuleFor(x => x.LogTime)
            .NotEmpty();

        RuleFor(x => x.Type)
            .IsInEnum();

        RuleFor(x => x.TransactionId)
            .MaximumLength(100)
            .When(x => !string.IsNullOrWhiteSpace(x.TransactionId));

        RuleFor(x => x.RawData)
            .MaximumLength(1000)
            .When(x => !string.IsNullOrWhiteSpace(x.RawData));
    }
}
