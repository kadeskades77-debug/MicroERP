using FluentValidation;
using MicroERP.Application.Features.Leaves.LeavePolicies.DTOs;
using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Leaves.LeavePolicies.Validators;

public class CreateLeavePolicyDtoValidator
    : AbstractValidator<CreateLeavePolicyDto>
{
    public CreateLeavePolicyDtoValidator()
    {
        RuleFor(x => x.LeaveType)
            .IsInEnum()
            .WithMessage("Invalid leave type.");


        RuleFor(x => x.LeaveType)
            .NotEqual(LeaveType.Unknown)
            .WithMessage("Leave type is required.");


        RuleFor(x => x.DaysPerMonth)
            .GreaterThanOrEqualTo(0)
            .WithMessage("Days per month must be greater than or equal to zero.");


        RuleFor(x => x.DaysPerMonth)
            .Must(x => ScaleOf(x) <= 2)
            .WithMessage("Days per month cannot have more than 2 decimal places.");


        RuleFor(x => x.MaximumDaysPerYear)
            .GreaterThanOrEqualTo(0)
            .WithMessage("Maximum days per year must be greater than or equal to zero.");


        RuleFor(x => x.MaxNegativeDays)
            .GreaterThanOrEqualTo(0)
            .WithMessage("Max negative days must be greater than or equal to zero.");


        RuleFor(x => x.MaximumDaysPerRequest)
            .GreaterThanOrEqualTo(0)
            .WithMessage("Maximum days per request must be greater than or equal to zero.");


        When(x => x.AllowNegativeBalance, () =>
        {
            RuleFor(x => x.MaxNegativeDays)
                .GreaterThan(0)
                .WithMessage("Max negative days must be greater than zero when negative balance is allowed.");
        });
    }


    private static int ScaleOf(decimal value)
    {
        var bits = decimal.GetBits(value);

        return (bits[3] >> 16) & 0x7F;
    }
}
