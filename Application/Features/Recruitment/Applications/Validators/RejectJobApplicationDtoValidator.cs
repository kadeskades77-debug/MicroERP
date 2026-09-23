using FluentValidation;
using MicroERP.Application.Features.Recruitment.Applications.DTOs;

namespace MicroERP.Application.Features.Recruitment.Applications.Validators;

public class RejectJobApplicationDtoValidator
    : AbstractValidator<RejectJobApplicationDto>
{
    public RejectJobApplicationDtoValidator()
    {
        RuleFor(x => x.Reason)
            .NotEmpty()
            .MaximumLength(2000);

        RuleFor(x => x.ScreeningNotes)
            .MaximumLength(2000)
            .When(x => x.ScreeningNotes is not null);
    }
}
