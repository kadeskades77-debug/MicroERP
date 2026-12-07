using FluentValidation;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs;

namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.Validators;

public class CreateAttendanceDtoValidator
    : AbstractValidator<CreateAttendanceDto>
{
    public CreateAttendanceDtoValidator()
    {
        // AttendanceRecords.Notes is nvarchar(500). Reject oversized notes
        // here so the request fails validation instead of the INSERT.
        RuleFor(x => x.Notes)
            .MaximumLength(500)
            .WithMessage(
                "Notes must not exceed 500 characters.");
    }
}
