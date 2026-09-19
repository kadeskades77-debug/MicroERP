using FluentValidation;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs;

namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.Validators;

public class CreateAttendanceDeviceDtoValidator
    : AbstractValidator<CreateAttendanceDeviceDto>
{
    public CreateAttendanceDeviceDtoValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .MaximumLength(100);

        RuleFor(x => x.DeviceCode)
            .NotEmpty()
            .MaximumLength(50);

        RuleFor(x => x.IpAddress)
            .MaximumLength(50)
            .When(x => !string.IsNullOrWhiteSpace(x.IpAddress));

        RuleFor(x => x.Location)
            .MaximumLength(200)
            .When(x => !string.IsNullOrWhiteSpace(x.Location));

        RuleFor(x => x.ConnectionType)
            .IsInEnum();
    }
}
