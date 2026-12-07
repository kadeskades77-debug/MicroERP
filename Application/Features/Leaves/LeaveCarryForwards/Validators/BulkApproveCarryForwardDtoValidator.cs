using FluentValidation;
using MicroERP.Application.Features.Leaves.LeaveCarryForwards.DTOs;

namespace MicroERP.Application.Features.Leaves.LeaveCarryForwards.Validators;

public class BulkApproveCarryForwardDtoValidator
    : AbstractValidator<BulkApproveCarryForwardDto>
{
    public BulkApproveCarryForwardDtoValidator()
    {
        RuleFor(x => x.Items)
            .NotNull()
            .WithMessage("Carry-forward items are required")

            // Q7 (Agent 1): null-safe — FluentValidation's default
            // Continue cascade runs this predicate even after NotNull
            // has already failed, so x can be null here.
            .Must(x => x is { Length: > 0 })
            .WithMessage("Carry-forward items are required");

        RuleForEach(x => x.Items)
            .SetValidator(new ApproveCarryForwardItemDtoValidator())
            .When(x => x.Items != null);
    }
}

public class ApproveCarryForwardItemDtoValidator
    : AbstractValidator<ApproveCarryForwardItemDto>
{
    public ApproveCarryForwardItemDtoValidator()
    {
        RuleFor(x => x.Id)
            .GreaterThan(0)
            .WithMessage("Carry-forward id is required");

        RuleFor(x => x.ApprovedDays)
            .GreaterThan(0)
            .WithMessage("Approved days must be greater than zero")
            .When(x => x.ApprovedDays.HasValue);
    }
}
