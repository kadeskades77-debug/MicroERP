using FluentValidation;
using MicroERP.Application.Features.Leaves.LeavePolicies.Recalculation.DTOs;

namespace MicroERP.Application.Features.Leaves.LeavePolicies.Recalculation.Validators;

public class RecalculationApplyDtoValidator
    : AbstractValidator<RecalculationApplyDto>
{
    public RecalculationApplyDtoValidator()
    {
        RuleFor(x => x.PreviewToken)
            .NotEmpty()
            .WithMessage("A fresh recalculation preview token is required.");


        RuleFor(x => x.ConfirmApply)
            .Equal(true)
            .WithMessage("Explicit confirmation is required to apply the recalculation.");
    }
}
