using FluentValidation;
using MicroERP.Application.Features.Leaves.LeavePolicies.DTOs;

namespace MicroERP.Application.Features.Leaves.LeavePolicies.Validators;

public class UpdateLeavePolicyDtoValidator
    : AbstractValidator<UpdateLeavePolicyDto>
{
    public UpdateLeavePolicyDtoValidator()
    {
        When(x => x.DaysPerMonth.HasValue, () =>
        {
            RuleFor(x => x.DaysPerMonth)
                .GreaterThanOrEqualTo(0)
                .WithMessage("Days per month must be greater than or equal to zero.");
        });


        When(x => x.MaximumDaysPerYear.HasValue, () =>
        {
            RuleFor(x => x.MaximumDaysPerYear)
                .GreaterThanOrEqualTo(0)
                .WithMessage("Maximum days per year must be greater than or equal to zero.");
        });


        When(x => x.MaxNegativeDays.HasValue, () =>
        {
            RuleFor(x => x.MaxNegativeDays)
                .GreaterThanOrEqualTo(0)
                .WithMessage("Max negative days must be greater than or equal to zero.");
        });


        When(x => x.AllowNegativeBalance == true && x.MaxNegativeDays.HasValue, () =>
        {
            RuleFor(x => x.MaxNegativeDays)
                .GreaterThan(0)
                .WithMessage("Max negative days must be greater than zero when negative balance is allowed.");
        });
    }
}
