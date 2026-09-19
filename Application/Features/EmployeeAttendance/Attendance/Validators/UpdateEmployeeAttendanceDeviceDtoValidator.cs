using FluentValidation;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs;

namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.Validators;

public class UpdateEmployeeAttendanceDeviceDtoValidator
    : AbstractValidator<UpdateEmployeeAttendanceDeviceDto>
{
    public UpdateEmployeeAttendanceDeviceDtoValidator()
    {
        RuleFor(x => x.DeviceEmployeeId)
            .NotEmpty()
            .MaximumLength(50);
    }
}
