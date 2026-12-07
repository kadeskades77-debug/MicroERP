using FluentValidation;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.OvertimePolicies.DTOs;

namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.OvertimePolicies.Validators;

public class CreateOvertimePolicyDtoValidator
    : AbstractValidator<CreateOvertimePolicyDto>
{
    public CreateOvertimePolicyDtoValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .WithMessage("Name is required.");


        RuleFor(x => x.Name)
            .MaximumLength(200)
            .WithMessage("Name cannot exceed 200 characters.");


        RuleFor(x => x.NormalMultiplier)
            .GreaterThanOrEqualTo(0)
            .WithMessage(
                "Normal multiplier must be greater than or equal to zero.");


        RuleFor(x => x.NormalMultiplier)
            .Must(x => ScaleOf(x) <= 2)
            .WithMessage(
                "Normal multiplier cannot have more than 2 decimal places.");


        RuleFor(x => x.WeekendMultiplier)
            .GreaterThanOrEqualTo(0)
            .WithMessage(
                "Weekend multiplier must be greater than or equal to zero.");


        RuleFor(x => x.WeekendMultiplier)
            .Must(x => ScaleOf(x) <= 2)
            .WithMessage(
                "Weekend multiplier cannot have more than 2 decimal places.");


        RuleFor(x => x.HolidayMultiplier)
            .GreaterThanOrEqualTo(0)
            .WithMessage(
                "Holiday multiplier must be greater than or equal to zero.");


        RuleFor(x => x.HolidayMultiplier)
            .Must(x => ScaleOf(x) <= 2)
            .WithMessage(
                "Holiday multiplier cannot have more than 2 decimal places.");


        RuleFor(x => x.MinimumWeekendHolidayWorkMinutes)
            .GreaterThanOrEqualTo(0)
            .WithMessage(
                "Minimum weekend/holiday work minutes must be greater than or equal to zero.");


        RuleFor(x => x.WorkingHoursPerDay)
            .GreaterThan(0)
            .WithMessage(
                "Working hours per day must be greater than zero.");


        RuleFor(x => x.MaxHoursPerDay)
            .GreaterThan(0)
            .WithMessage(
                "Max hours per day must be greater than zero.");


        RuleFor(x => x.MinimumNormalOvertimeMinutes)
            .GreaterThanOrEqualTo(0)
            .WithMessage(
                "Minimum normal overtime minutes must be greater than or equal to zero.");
    }


    private static int ScaleOf(decimal value)
    {
        var bits = decimal.GetBits(value);

        return (bits[3] >> 16) & 0x7F;
    }
}
