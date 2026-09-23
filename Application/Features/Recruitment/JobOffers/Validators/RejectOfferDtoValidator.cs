using FluentValidation;
using MicroERP.Application.Features.Recruitment.JobOffers.DTOs;

namespace MicroERP.Application.Features.Recruitment.JobOffers.Validators;

public class RejectOfferDtoValidator
    : AbstractValidator<RejectOfferDto>
{
    public RejectOfferDtoValidator()
    {
        RuleFor(x => x.DecisionNotes)
            .NotEmpty()
            .MaximumLength(2000);
    }
}
