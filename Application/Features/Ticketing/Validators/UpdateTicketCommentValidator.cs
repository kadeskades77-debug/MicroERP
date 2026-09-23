using FluentValidation;
using MicroERP.Application.Features.Ticketing.DTOs;
namespace MicroERP.Application.Features.Ticketing.Validators;
public class UpdateTicketCommentValidator : AbstractValidator<UpdateTicketCommentDto>
{
    public UpdateTicketCommentValidator()
    {
        RuleFor(x => x.Comment)
            .NotEmpty()
            .When(x => x.Comment is not null);
        RuleFor(x => x.Comment).MaximumLength(5000);
    }
}
