using FluentValidation;
using MicroERP.Application.Features.Payrolls.Reports.DTOs;

namespace MicroERP.Application.Features.Payrolls.Reports.Validators;

public class PayrollComparisonFilterValidator
    : AbstractValidator<PayrollComparisonFilterDto>
{
    public PayrollComparisonFilterValidator()
    {
        RuleFor(x => x.BasePeriodId)
            .GreaterThan(0);

        RuleFor(x => x.ComparisonPeriodId)
            .GreaterThan(0);

        RuleFor(x => x.ComparisonPeriodId)
            .NotEqual(x => x.BasePeriodId)
            .WithMessage("Base period and comparison period must be different.");
    }
}
