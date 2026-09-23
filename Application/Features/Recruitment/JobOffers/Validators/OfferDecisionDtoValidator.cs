using FluentValidation;
using MicroERP.Application.Features.Recruitment.JobOffers.DTOs;

namespace MicroERP.Application.Features.Recruitment.JobOffers.Validators;

public class OfferDecisionDtoValidator
    : AbstractValidator<OfferDecisionDto>
{
    public OfferDecisionDtoValidator()
    {
        RuleFor(x => x.DecisionNotes)
            .MaximumLength(2000)
            .When(x => x.DecisionNotes is not null);
    }
}
