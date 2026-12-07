using FluentValidation;
using MicroERP.Application.Features.Ticketing.DTOs;
namespace MicroERP.Application.Features.Ticketing.Validators;
public class AssignTicketValidator : AbstractValidator<AssignTicketDto>
{
    public AssignTicketValidator()
    {
        RuleFor(x => x.TicketId).GreaterThan(0);
        RuleFor(x => x.DepartmentId).GreaterThan(0).When(x => x.DepartmentId.HasValue);
        RuleFor(x => x.EmployeeId).GreaterThan(0).When(x => x.EmployeeId.HasValue);

        // D-11: at least one routing target is required — either a
        // responsible department (department-only routing) or an
        // individual assignee (department derived from the employee).
        RuleFor(x => x)
            .Must(x => x.DepartmentId.HasValue || x.EmployeeId.HasValue)
            .WithMessage("A responsible department or an assigned employee is required.");
    }
}
