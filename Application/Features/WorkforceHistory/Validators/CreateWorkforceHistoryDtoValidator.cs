using FluentValidation;
using MicroERP.Application.Features.WorkforceHistory.DTOs;

namespace MicroERP.Application.Features.WorkforceHistory.Validators;

public class CreateWorkforceHistoryDtoValidator
    : AbstractValidator<CreateWorkforceHistoryDto>
{
    public CreateWorkforceHistoryDtoValidator()
    {
        RuleFor(x => x.Year)
            .InclusiveBetween(2000, 2100);

        RuleFor(x => x.Month)
            .InclusiveBetween(1, 12);

        RuleFor(x => x.EmployeeCount)
            .GreaterThanOrEqualTo(0);
    }
}
