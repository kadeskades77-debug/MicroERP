using FluentValidation;
using MicroERP.Application.Features.Payrolls.PayrollPolicies.DTOs;

namespace MicroERP.Application.Features.Payrolls.PayrollPolicies.Validators;

public class UpdatePayrollPolicyDtoValidator
    : AbstractValidator<UpdatePayrollPolicyDto>
{
    public UpdatePayrollPolicyDtoValidator()
    {
        When(x => x.Name != null, () =>
        {
            RuleFor(x => x.Name)
                .NotEmpty()
                .WithMessage("Name is required.");


            RuleFor(x => x.Name)
                .MaximumLength(100)
                .WithMessage("Name cannot exceed 100 characters.");
        });


        When(x => x.WorkingDays.HasValue, () =>
        {
            RuleFor(x => x.WorkingDays)
                .GreaterThan(0)
                .WithMessage("Working days must be greater than zero.");
        });


        When(x => x.WorkingMinutesPerDay.HasValue, () =>
        {
            RuleFor(x => x.WorkingMinutesPerDay)
                .GreaterThan(0)
                .WithMessage("Working minutes per day must be greater than zero.");
        });


        When(x => x.MonthlyFreeMinutes.HasValue, () =>
        {
            RuleFor(x => x.MonthlyFreeMinutes)
                .GreaterThanOrEqualTo(0)
                .WithMessage("Monthly free minutes must be greater than or equal to zero.");
        });


        When(x => x.AbsentDeductionFactor.HasValue, () =>
        {
            RuleFor(x => x.AbsentDeductionFactor)
                .GreaterThanOrEqualTo(0)
                .WithMessage("Absent deduction factor must be greater than or equal to zero.");


            RuleFor(x => x.AbsentDeductionFactor)
                .Must(x => x.HasValue && ScaleOf(x.Value) <= 2)
                .WithMessage("Absent deduction factor cannot have more than 2 decimal places.");
        });


        When(x => x.PartialAttendanceCalculationType.HasValue, () =>
        {
            RuleFor(x => x.PartialAttendanceCalculationType)
                .IsInEnum()
                .WithMessage("Invalid partial attendance calculation type.");
        });


        When(x => x.PartialAttendanceWithPermissionPercentage.HasValue, () =>
        {
            RuleFor(x => x.PartialAttendanceWithPermissionPercentage)
                .GreaterThanOrEqualTo(0)
                .WithMessage("Partial attendance percentage with permission must be greater than or equal to zero.");


            RuleFor(x => x.PartialAttendanceWithPermissionPercentage)
                .Must(x => x.HasValue && ScaleOf(x.Value) <= 2)
                .WithMessage("Partial attendance percentage with permission cannot have more than 2 decimal places.");
        });


        When(x => x.PartialAttendanceWithoutPermissionPercentage.HasValue, () =>
        {
            RuleFor(x => x.PartialAttendanceWithoutPermissionPercentage)
                .GreaterThanOrEqualTo(0)
                .WithMessage("Partial attendance percentage without permission must be greater than or equal to zero.");


            RuleFor(x => x.PartialAttendanceWithoutPermissionPercentage)
                .Must(x => x.HasValue && ScaleOf(x.Value) <= 2)
                .WithMessage("Partial attendance percentage without permission cannot have more than 2 decimal places.");
        });


        When(x => x.PartialAttendanceWithPermissionDeductionFactor.HasValue, () =>
        {
            RuleFor(x => x.PartialAttendanceWithPermissionDeductionFactor)
                .GreaterThanOrEqualTo(0)
                .WithMessage("Partial attendance deduction factor with permission must be greater than or equal to zero.");


            RuleFor(x => x.PartialAttendanceWithPermissionDeductionFactor)
                .Must(x => x.HasValue && ScaleOf(x.Value) <= 2)
                .WithMessage("Partial attendance deduction factor with permission cannot have more than 2 decimal places.");
        });


        When(x => x.PartialAttendanceWithoutPermissionDeductionFactor.HasValue, () =>
        {
            RuleFor(x => x.PartialAttendanceWithoutPermissionDeductionFactor)
                .GreaterThanOrEqualTo(0)
                .WithMessage("Partial attendance deduction factor without permission must be greater than or equal to zero.");


            RuleFor(x => x.PartialAttendanceWithoutPermissionDeductionFactor)
                .Must(x => x.HasValue && ScaleOf(x.Value) <= 2)
                .WithMessage("Partial attendance deduction factor without permission cannot have more than 2 decimal places.");
        });
    }


    private static int ScaleOf(decimal value)
    {
        var bits = decimal.GetBits(value);

        return (bits[3] >> 16) & 0x7F;
    }
}
