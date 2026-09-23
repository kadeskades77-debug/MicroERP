using FluentValidation;
using MicroERP.Application.Features.Recruitment.Candidates.DTOs;

namespace MicroERP.Application.Features.Recruitment.Candidates.Validators;

public class CreateCandidateDtoValidator : AbstractValidator<CreateCandidateDto>
{
    public CreateCandidateDtoValidator()
    {
        RuleFor(x => x.FullName)
            .NotEmpty()
            .MaximumLength(200);

        RuleFor(x => x.Email)
            .NotEmpty()
            .EmailAddress()
            .MaximumLength(200)
            .When(x => !string.IsNullOrWhiteSpace(x.Email));

        RuleFor(x => x.Phone)
            .MaximumLength(20)
            .When(x => x.Phone is not null);

        RuleFor(x => x)
            .Must(x =>
                !string.IsNullOrWhiteSpace(x.Email) ||
                !string.IsNullOrWhiteSpace(x.Phone))
            .WithMessage("At least one of email or phone is required.");

        RuleFor(x => x.Source)
            .IsInEnum();

        RuleFor(x => x.CurrentTitle)
            .MaximumLength(200)
            .When(x => x.CurrentTitle is not null);

        RuleFor(x => x.YearsOfExperience)
            .InclusiveBetween(0, 100);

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
