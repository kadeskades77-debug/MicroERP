using FluentValidation;
using MicroERP.Application.Features.Recruitment.Applications.DTOs;

namespace MicroERP.Application.Features.Recruitment.Applications.Validators;

public class UpdateJobApplicationDtoValidator
    : AbstractValidator<UpdateJobApplicationDto>
{
    public UpdateJobApplicationDtoValidator()
    {
        RuleFor(x => x.CoverLetter)
            .MaximumLength(5000)
            .When(x => x.CoverLetter is not null);
    }
}
