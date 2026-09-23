using FluentValidation;
using MicroERP.Application.Features.Recruitment.Applications.DTOs;

namespace MicroERP.Application.Features.Recruitment.Applications.Validators;

public class ScreeningDtoValidator : AbstractValidator<ScreeningDto>
{
    public ScreeningDtoValidator()
    {
        RuleFor(x => x.ScreeningNotes)
            .MaximumLength(2000)
            .When(x => x.ScreeningNotes is not null);
    }
}
