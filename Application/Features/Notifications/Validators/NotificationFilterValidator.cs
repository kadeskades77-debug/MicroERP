using FluentValidation;
using MicroERP.Application.Features.Notifications.DTOs;

namespace MicroERP.Application.Features.Notifications.Validators;

public class NotificationFilterValidator : AbstractValidator<NotificationFilterDto>
{
    public NotificationFilterValidator()
    {
        RuleFor(x => x.PageNumber)
            .GreaterThan(0);

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, 100);
    }
}
