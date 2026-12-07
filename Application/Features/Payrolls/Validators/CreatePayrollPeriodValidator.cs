using FluentValidation;
using MicroERP.Application.Features.Payrolls.DTOs;

namespace MicroERP.Application.Features.Payrolls.Validators;

public class CreatePayrollPeriodValidator
    : AbstractValidator<CreatePayrollPeriodDto>
{
    public CreatePayrollPeriodValidator()
    {
        RuleFor(x => x.Year)
            .InclusiveBetween(2000, 2100);


        RuleFor(x => x.Month)
            .InclusiveBetween(1, 12);


        RuleFor(x => x)
            .Must(x =>
                x.StartDate.HasValue ==
                x.EndDate.HasValue)
            .When(x =>
                x.StartDate.HasValue ||
                x.EndDate.HasValue)
            .WithMessage(
                "StartDate and EndDate must both be provided or both be omitted.");


        RuleFor(x => x)
            .Must(x =>
                !x.StartDate.HasValue ||
                !x.EndDate.HasValue ||
                x.StartDate.Value <= x.EndDate.Value)
            .When(x =>
                x.StartDate.HasValue &&
                x.EndDate.HasValue)
            .WithMessage(
                "StartDate must be on or before EndDate.");
    }
}