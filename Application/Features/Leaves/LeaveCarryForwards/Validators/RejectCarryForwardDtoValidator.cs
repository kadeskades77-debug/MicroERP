using FluentValidation;
using MicroERP.Application.Features.Leaves.LeaveCarryForwards.DTOs;

namespace MicroERP.Application.Features.Leaves.LeaveCarryForwards.Validators;

public class RejectCarryForwardDtoValidator
    : AbstractValidator<RejectCarryForwardDto>
{
    public RejectCarryForwardDtoValidator()
    {
        RuleFor(x => x.RejectionReason)
            .NotEmpty()
            .WithMessage("Rejection reason is required")

            .MaximumLength(500)
            .WithMessage("Rejection reason cannot exceed 500 characters");
    }
}
