using FluentValidation;
using MicroERP.Application.Features.Payrolls.EmployeeLoans.DTOs;

namespace MicroERP.Application.Features.Payrolls.EmployeeLoans.Validators
{
    // G6 (AD-15): 0 < e, whole integer, fractional rejected.
    // The upper bound e <= G_before depends on live loan state and is
    // enforced in the service at both request creation and approval.
    public class CreateEarlyRepaymentValidator
        : AbstractValidator<CreateEarlyRepaymentDto>
    {
        public CreateEarlyRepaymentValidator()
        {
            RuleFor(x => x.Amount)
                .GreaterThan(0)
                .WithMessage(
                    "Early repayment amount must be greater than zero.");

            RuleFor(x => x.Amount)
                .Must(x => x == decimal.Truncate(x))
                .WithMessage(
                    "Early repayment amount must be a whole number.");
        }
    }
}
