using FluentValidation;
using MicroERP.Application.Features.Leaves.EmployeeLeaveBalances.DTOs;

namespace MicroERP.Application.Features.Leaves.EmployeeLeaveBalances.Validators;

public class UpdateLeaveBalanceDtoValidator
    : AbstractValidator<UpdateLeaveBalanceDto>
{
    public UpdateLeaveBalanceDtoValidator()
    {
        RuleFor(x => x.TotalDays)
            .GreaterThanOrEqualTo(0)
            .WithMessage("Total days must be greater than or equal to zero.");
    }
}
