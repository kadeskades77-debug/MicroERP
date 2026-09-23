using FluentValidation;
using MicroERP.Application.Features.Recruitment.JobOffers.DTOs;

namespace MicroERP.Application.Features.Recruitment.JobOffers.Validators;

public class CreateJobOfferDtoValidator
    : AbstractValidator<CreateJobOfferDto>
{
    public CreateJobOfferDtoValidator()
    {
        RuleFor(x => x.JobApplicationId)
            .GreaterThan(0);

        RuleFor(x => x.Salary)
            .GreaterThan(0);

        RuleFor(x => x.StartDate)
            .Must(x => x != default &&
                       x.Date >= DateTime.UtcNow.Date)
            .WithMessage(
                "Start date must be today or later.");

        RuleFor(x => x.ExpiryDate)
            .Must(x => x != default &&
                       x.Date >= DateTime.UtcNow.Date)
            .WithMessage(
                "Expiry date must be today or later.");

        RuleFor(x => x.ExpiryDate)
            .Must((dto, expiry) =>
                expiry != default &&
                dto.StartDate != default &&
                expiry.Date >= dto.StartDate.Date)
            .WithMessage(
                "Expiry date cannot be before start date.");

        RuleFor(x => x.Benefits)
            .MaximumLength(2000)
            .When(x => x.Benefits is not null);

        RuleFor(x => x.TermsNotes)
            .MaximumLength(2000)
            .When(x => x.TermsNotes is not null);
    }
}
