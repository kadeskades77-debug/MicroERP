using FluentValidation;
using MicroERP.Application.Features.Recruitment.Applications.DTOs;

namespace MicroERP.Application.Features.Recruitment.Applications.Validators;

public class CreateJobApplicationDtoValidator
    : AbstractValidator<CreateJobApplicationDto>
{
    public CreateJobApplicationDtoValidator()
    {
        RuleFor(x => x.JobVacancyId)
            .GreaterThan(0);

        RuleFor(x => x.CandidateId)
            .GreaterThan(0);

        RuleFor(x => x.CoverLetter)
            .MaximumLength(5000)
            .When(x => x.CoverLetter is not null);
    }
}
