using FluentValidation;
using MicroERP.Application.Features.Recruitment.PublicCareers.DTOs;

namespace MicroERP.Application.Features.Recruitment.PublicCareers.Validators;

public class PublicApplyDtoValidator : AbstractValidator<PublicApplyDto>
{
    public PublicApplyDtoValidator()
    {
        RuleFor(x => x.JobVacancyId)
            .GreaterThan(0);

        RuleFor(x => x.FullName)
            .NotEmpty()
            .WithMessage("Full name is required.")
            .MaximumLength(200)
            .WithMessage("Full name must not exceed 200 characters.");

        RuleFor(x => x.Email)
            .NotEmpty()
            .WithMessage("Email is required.")
            .EmailAddress()
            .WithMessage("A valid email address is required.")
            .MaximumLength(200)
            .WithMessage("Email must not exceed 200 characters.");

        RuleFor(x => x.Phone)
            .MaximumLength(20)
            .When(x => x.Phone is not null)
            .WithMessage("Phone number must not exceed 20 characters.");

        RuleFor(x => x.YearsOfExperience)
            .InclusiveBetween(0, 100)
            .When(x => x.YearsOfExperience.HasValue)
            .WithMessage("Years of experience must be between 0 and 100.");

        RuleFor(x => x.CoverLetter)
            .MaximumLength(5000)
            .When(x => x.CoverLetter is not null)
            .WithMessage("Cover letter must not exceed 5000 characters.");

        RuleFor(x => x.CvFile)
            .NotNull()
            .WithMessage("CV file is required.");
    }
}
