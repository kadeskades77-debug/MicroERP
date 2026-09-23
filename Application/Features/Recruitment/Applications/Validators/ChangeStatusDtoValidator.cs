using FluentValidation;
using MicroERP.Application.Features.Recruitment.Applications.DTOs;

namespace MicroERP.Application.Features.Recruitment.Applications.Validators;

public class ChangeStatusDtoValidator
    : AbstractValidator<ChangeStatusDto>
{
    public ChangeStatusDtoValidator()
    {
        RuleFor(x => x.NewStatus)
            .IsInEnum();
    }
}
