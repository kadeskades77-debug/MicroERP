using FluentValidation;
using MicroERP.Application.Features.Authorization.Auth.DTOs;

namespace MicroERP.Application.Features.Authorization.Auth.Validators;

public class ChangeUserNameDtoValidator : AbstractValidator<ChangeUserNameDto>
{
    public ChangeUserNameDtoValidator()
    {
        RuleFor(x => x.UserName)
            .NotEmpty().WithMessage("Username is required.")
            .MaximumLength(256);
    }
}
