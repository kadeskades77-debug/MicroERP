using FluentValidation;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs;

namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.Validators;

public class UpdateAttendanceDeviceDtoValidator
    : AbstractValidator<UpdateAttendanceDeviceDto>
{
    public UpdateAttendanceDeviceDtoValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .MaximumLength(100)
            .When(x => !string.IsNullOrWhiteSpace(x.Name));

        RuleFor(x => x.IpAddress)
            .MaximumLength(50)
            .When(x => !string.IsNullOrWhiteSpace(x.IpAddress));

        RuleFor(x => x.Location)
            .MaximumLength(200)
            .When(x => !string.IsNullOrWhiteSpace(x.Location));

        RuleFor(x => x.ConnectionType)
            .IsInEnum()
            .When(x => x.ConnectionType.HasValue);
    }
}
