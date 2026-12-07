using FluentValidation;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs;
using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.Validators;

public class CreateAttendanceCorrectionValidator
    : AbstractValidator<CreateAttendanceCorrectionDto>
{
    public CreateAttendanceCorrectionValidator()
    {
        RuleFor(x => x.AttendanceRecordId)
            .GreaterThan(0);

        RuleFor(x => x.Reason)
            .NotEmpty()
            .MaximumLength(500);

        RuleFor(x => x.ShiftNumber)
            .Must(shiftNumber =>
                Enum.IsDefined(typeof(ShiftNumber), shiftNumber))
            .WithMessage(
                "Shift number is not a valid shift.");

        RuleFor(x => x)
            .Must(HaveBothTimes)
            .When(x =>
                x.ShiftNumber == ShiftNumber.First ||
                x.ShiftNumber == ShiftNumber.Second)
            .WithMessage(
                "New check-in and new check-out are required for the selected shift.");

        RuleFor(x => x)
            .Must(HaveOrderedTimes)
            .When(x =>
                x.ShiftNumber == ShiftNumber.First ||
                x.ShiftNumber == ShiftNumber.Second)
            .WithMessage(
                "New check-out must be after new check-in.");

        RuleFor(x => x)
            .Must(HaveAdditionalTimeOrdering)
            .When(x => x.ShiftNumber == ShiftNumber.None)
            .WithMessage(
                "New check-out must be after new check-in.");

        RuleFor(x => x)
            .Must(HaveAnyChange)
            .WithMessage(
                "At least one value must be changed.");

        RuleFor(x => x)
            .Must(HaveTimeChange)
            .When(x =>
                x.NewStatus.HasValue &&
                !x.NewCheckIn.HasValue &&
                !x.NewCheckOut.HasValue)
            .WithMessage(
                "Status-only corrections are not supported. Provide new check-in or check-out times.");
    }

    private static bool HaveAnyChange(
        CreateAttendanceCorrectionDto dto)
    {
        return dto.NewCheckIn.HasValue ||
               dto.NewCheckOut.HasValue ||
               dto.NewStatus.HasValue;
    }

    private static bool HaveTimeChange(
        CreateAttendanceCorrectionDto dto)
    {
        return dto.NewCheckIn.HasValue ||
               dto.NewCheckOut.HasValue;
    }

    private static bool HaveBothTimes(
        CreateAttendanceCorrectionDto dto)
    {
        return dto.NewCheckIn.HasValue &&
               dto.NewCheckOut.HasValue;
    }

    private static bool HaveOrderedTimes(
        CreateAttendanceCorrectionDto dto)
    {
        return !dto.NewCheckIn.HasValue ||
               !dto.NewCheckOut.HasValue ||
               dto.NewCheckIn.Value != dto.NewCheckOut.Value;
    }

    private static bool HaveAdditionalTimeOrdering(
        CreateAttendanceCorrectionDto dto)
    {
        return !dto.NewCheckIn.HasValue ||
               !dto.NewCheckOut.HasValue ||
               dto.NewCheckOut.Value >= dto.NewCheckIn.Value;
    }
}
