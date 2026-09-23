using FluentValidation;
using MicroERP.Application.Features.Recruitment.Interviews.DTOs;

namespace MicroERP.Application.Features.Recruitment.Interviews.Validators;

public class NoShowInterviewDtoValidator
    : AbstractValidator<NoShowInterviewDto>
{
    public NoShowInterviewDtoValidator()
    {
        RuleFor(x => x.Notes)
            .MaximumLength(2000)
            .When(x => x.Notes is not null);
    }
}
