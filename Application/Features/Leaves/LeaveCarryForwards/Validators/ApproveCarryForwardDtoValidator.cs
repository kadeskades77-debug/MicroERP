using FluentValidation;
using MicroERP.Application.Features.Leaves.LeaveCarryForwards.DTOs;

namespace MicroERP.Application.Features.Leaves.LeaveCarryForwards.Validators;

public class ApproveCarryForwardDtoValidator
    : AbstractValidator<ApproveCarryForwardDto>
{
    public ApproveCarryForwardDtoValidator()
    {
        RuleFor(x => x.ApprovedDays)
            .GreaterThan(0)
            .WithMessage("Approved days must be greater than zero")
            .When(x => x.ApprovedDays.HasValue);
    }
}
