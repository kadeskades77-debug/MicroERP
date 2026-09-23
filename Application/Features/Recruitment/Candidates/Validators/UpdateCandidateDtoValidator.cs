using FluentValidation;
using MicroERP.Application.Features.Recruitment.Candidates.DTOs;

namespace MicroERP.Application.Features.Recruitment.Candidates.Validators;

public class UpdateCandidateDtoValidator : AbstractValidator<UpdateCandidateDto>
{
    public UpdateCandidateDtoValidator()
    {
        RuleFor(x => x.FullName)
            .NotEmpty()
            .When(x => x.FullName is not null)
            .WithMessage("Full name is required.");

        RuleFor(x => x.FullName)
            .MaximumLength(200)
            .When(x => x.FullName is not null);

        RuleFor(x => x.Email)
            .EmailAddress()
            .When(x => !string.IsNullOrWhiteSpace(x.Email))
            .WithMessage("Email is not valid.");

        RuleFor(x => x.Email)
            .MaximumLength(200)
            .When(x => x.Email is not null);

        RuleFor(x => x.Phone)
            .MaximumLength(20)
            .When(x => x.Phone is not null);

        RuleFor(x => x.Source)
            .IsInEnum()
            .When(x => x.Source.HasValue);

        RuleFor(x => x.CurrentTitle)
            .MaximumLength(200)
            .When(x => x.CurrentTitle is not null);

        RuleFor(x => x.YearsOfExperience)
            .InclusiveBetween(0, 100)
            .When(x => x.YearsOfExperience.HasValue);

        RuleFor(x => x.ExpectedSalary)
            .GreaterThanOrEqualTo(0)
            .When(x => x.ExpectedSalary.HasValue);

        RuleFor(x => x.LinkedinUrl)
            .Must(BeValidUrl)
            .When(x => !string.IsNullOrWhiteSpace(x.LinkedinUrl))
            .WithMessage("LinkedIn URL is not valid.")
            .MaximumLength(500);

        RuleFor(x => x.PortfolioUrl)
            .Must(BeValidUrl)
            .When(x => !string.IsNullOrWhiteSpace(x.PortfolioUrl))
            .WithMessage("Portfolio URL is not valid.")
            .MaximumLength(500);

        RuleFor(x => x.Notes)
            .MaximumLength(2000)
            .When(x => x.Notes is not null);
    }

    private static bool BeValidUrl(string? value)
    {
        return Uri.TryCreate(
                   value,
                   UriKind.Absolute,
                   out var uri) &&
               (uri.Scheme == Uri.UriSchemeHttp ||
                uri.Scheme == Uri.UriSchemeHttps);
    }
}
