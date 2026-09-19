using FluentValidation;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs;

namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.Validators;

public class CreateEmployeeAttendanceDeviceDtoValidator
    : AbstractValidator<CreateEmployeeAttendanceDeviceDto>
{
    public CreateEmployeeAttendanceDeviceDtoValidator()
    {
        RuleFor(x => x.EmployeeId)
            .GreaterThan(0);

        RuleFor(x => x.AttendanceDeviceId)
            .GreaterThan(0);

        RuleFor(x => x.DeviceEmployeeId)
            .NotEmpty()
            .MaximumLength(50);
    }
}
