using FluentValidation;
using MicroERP.Application.Features.Payrolls.PayrollPolicies.DTOs;
using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Payrolls.PayrollPolicies.Validators;

public class CreatePayrollPolicyDtoValidator
    : AbstractValidator<CreatePayrollPolicyDto>
{
    public CreatePayrollPolicyDtoValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .WithMessage("Name is required.");


        RuleFor(x => x.Name)
            .MaximumLength(100)
            .WithMessage("Name cannot exceed 100 characters.");


        RuleFor(x => x.WorkingDays)
            .GreaterThan(0)
            .WithMessage("Working days must be greater than zero.");


        RuleFor(x => x.WorkingMinutesPerDay)
            .GreaterThan(0)
            .WithMessage("Working minutes per day must be greater than zero.");


        RuleFor(x => x.MonthlyFreeMinutes)
            .GreaterThanOrEqualTo(0)
            .WithMessage("Monthly free minutes must be greater than or equal to zero.");


        RuleFor(x => x.AbsentDeductionFactor)
            .GreaterThanOrEqualTo(0)
            .WithMessage("Absent deduction factor must be greater than or equal to zero.");


        RuleFor(x => x.AbsentDeductionFactor)
            .Must(x => ScaleOf(x) <= 2)
            .WithMessage("Absent deduction factor cannot have more than 2 decimal places.");


        RuleFor(x => x.PartialAttendanceCalculationType)
            .IsInEnum()
            .WithMessage("Invalid partial attendance calculation type.");


        RuleFor(x => x.PartialAttendanceWithPermissionPercentage)
            .GreaterThanOrEqualTo(0)
            .WithMessage("Partial attendance percentage with permission must be greater than or equal to zero.");


        RuleFor(x => x.PartialAttendanceWithPermissionPercentage)
            .Must(x => ScaleOf(x) <= 2)
            .WithMessage("Partial attendance percentage with permission cannot have more than 2 decimal places.");


        RuleFor(x => x.PartialAttendanceWithoutPermissionPercentage)
            .GreaterThanOrEqualTo(0)
            .WithMessage("Partial attendance percentage without permission must be greater than or equal to zero.");


        RuleFor(x => x.PartialAttendanceWithoutPermissionPercentage)
            .Must(x => ScaleOf(x) <= 2)
            .WithMessage("Partial attendance percentage without permission cannot have more than 2 decimal places.");


        RuleFor(x => x.PartialAttendanceWithPermissionDeductionFactor)
            .GreaterThanOrEqualTo(0)
            .WithMessage("Partial attendance deduction factor with permission must be greater than or equal to zero.");


        RuleFor(x => x.PartialAttendanceWithPermissionDeductionFactor)
            .Must(x => ScaleOf(x) <= 2)
            .WithMessage("Partial attendance deduction factor with permission cannot have more than 2 decimal places.");


        RuleFor(x => x.PartialAttendanceWithoutPermissionDeductionFactor)
            .GreaterThanOrEqualTo(0)
            .WithMessage("Partial attendance deduction factor without permission must be greater than or equal to zero.");


        RuleFor(x => x.PartialAttendanceWithoutPermissionDeductionFactor)
            .Must(x => ScaleOf(x) <= 2)
            .WithMessage("Partial attendance deduction factor without permission cannot have more than 2 decimal places.");
    }


    private static int ScaleOf(decimal value)
    {
        var bits = decimal.GetBits(value);

        return (bits[3] >> 16) & 0x7F;
    }
}
