using FluentValidation;
using MicroERP.Application.Features.Notifications.DTOs;

namespace MicroERP.Application.Features.Notifications.Validators;

public class CreateNotificationValidator : AbstractValidator<CreateNotificationDto>
{
    public CreateNotificationValidator()
    {
        RuleFor(x => x.RecipientUserId)
            .NotEmpty()
            .MaximumLength(450);

        RuleFor(x => x.Title)
            .NotEmpty()
            .MaximumLength(250);

        RuleFor(x => x.Message)
            .NotEmpty()
            .MaximumLength(2000);

        RuleFor(x => x.Module)
            .MaximumLength(100)
            .When(x => x.Module is not null);

        RuleFor(x => x.EntityType)
            .MaximumLength(100)
            .When(x => x.EntityType is not null);
    }
}
