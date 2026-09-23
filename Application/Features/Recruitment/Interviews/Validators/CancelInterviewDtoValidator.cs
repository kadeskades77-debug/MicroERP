using FluentValidation;
using MicroERP.Application.Features.Recruitment.Interviews.DTOs;

namespace MicroERP.Application.Features.Recruitment.Interviews.Validators;

public class CancelInterviewDtoValidator
    : AbstractValidator<CancelInterviewDto>
{
    public CancelInterviewDtoValidator()
    {
        RuleFor(x => x.CancelReason)
            .NotEmpty()
            .WithMessage("Cancel reason is required.")
            .MaximumLength(2000);
    }
}
