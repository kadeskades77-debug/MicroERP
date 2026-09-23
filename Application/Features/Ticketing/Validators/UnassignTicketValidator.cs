using FluentValidation;
using MicroERP.Application.Features.Ticketing.DTOs;
namespace MicroERP.Application.Features.Ticketing.Validators;
public class UnassignTicketValidator : AbstractValidator<UnassignTicketDto>
{
    public UnassignTicketValidator()
    {
        RuleFor(x => x.TicketId).GreaterThan(0);
        RuleFor(x => x.Notes).MaximumLength(2000);
    }
}
