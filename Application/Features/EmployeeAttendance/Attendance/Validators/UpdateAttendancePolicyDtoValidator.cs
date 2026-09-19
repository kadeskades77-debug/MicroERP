using FluentValidation;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs;

namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.Validators;

public class UpdateAttendancePolicyDtoValidator
    : AbstractValidator<UpdateAttendancePolicyDto>
{
    public UpdateAttendancePolicyDtoValidator()
    {
        When(x => x.Name != null, () =>
        {
            RuleFor(x => x.Name)
                .NotEmpty()
                .MaximumLength(100);
        });


        When(x => x.AbsentPenaltyPoints.HasValue, () =>
        {
            RuleFor(x => x.AbsentPenaltyPoints!.Value)
                .GreaterThanOrEqualTo(0);
        });


        When(x => x.PartialAttendancePenaltyPoints.HasValue, () =>
        {
            RuleFor(x => x.PartialAttendancePenaltyPoints!.Value)
                .GreaterThanOrEqualTo(0);
        });


        When(x => x.MissingCheckInPenaltyPoints.HasValue, () =>
        {
            RuleFor(x => x.MissingCheckInPenaltyPoints!.Value)
                .GreaterThanOrEqualTo(0);
        });


        When(x => x.MissingCheckOutPenaltyPoints.HasValue, () =>
        {
            RuleFor(x => x.MissingCheckOutPenaltyPoints!.Value)
                .GreaterThanOrEqualTo(0);
        });


        When(x => x.LateGraceMinutes.HasValue, () =>
        {
            RuleFor(x => x.LateGraceMinutes!.Value)
                .GreaterThanOrEqualTo(0);
        });


        When(x => x.LateMinutesPerPenaltyPoint.HasValue, () =>
        {
            RuleFor(x => x.LateMinutesPerPenaltyPoint!.Value)
                .GreaterThan(0);
        });


        When(x => x.LostTimeGraceMinutes.HasValue, () =>
        {
            RuleFor(x => x.LostTimeGraceMinutes!.Value)
                .GreaterThanOrEqualTo(0);
        });


        When(x => x.LostMinutesPerPenaltyPoint.HasValue, () =>
        {
            RuleFor(x => x.LostMinutesPerPenaltyPoint!.Value)
                .GreaterThan(0);
        });


        When(x => x.MinimumWorkMinutes.HasValue, () =>
        {
            RuleFor(x => x.MinimumWorkMinutes!.Value)
                .GreaterThan(0);
        });


        When(x => x.MinimumPerformanceScore.HasValue, () =>
        {
            RuleFor(x => x.MinimumPerformanceScore!.Value)
                .InclusiveBetween(0, 100);
        });


        When(x => x.MaximumPerformanceScore.HasValue, () =>
        {
            RuleFor(x => x.MaximumPerformanceScore!.Value)
                .InclusiveBetween(0, 100);
        });
    }
}
