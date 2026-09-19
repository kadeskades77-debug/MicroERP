using FluentValidation;
using MicroERP.Application.Features.WorkforceHistory.DTOs;

namespace MicroERP.Application.Features.WorkforceHistory.Validators;

public class UpdateWorkforceHistoryDtoValidator
    : AbstractValidator<UpdateWorkforceHistoryDto>
{
    public UpdateWorkforceHistoryDtoValidator()
    {
        RuleFor(x => x.Year)
            .InclusiveBetween(2000, 2100)
            .When(x => x.Year.HasValue);

        RuleFor(x => x.Month)
            .InclusiveBetween(1, 12)
            .When(x => x.Month.HasValue);

        RuleFor(x => x.EmployeeCount)
            .GreaterThanOrEqualTo(0)
            .When(x => x.EmployeeCount.HasValue);
    }
}
