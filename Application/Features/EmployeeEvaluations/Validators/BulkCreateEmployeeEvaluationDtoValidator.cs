using FluentValidation;

namespace MicroERP.Application.Features.EmployeeEvaluations.Validators;

public class BulkCreateEmployeeEvaluationDtoValidator
    : AbstractValidator<BulkCreateEmployeeEvaluationDto>
{
    public BulkCreateEmployeeEvaluationDtoValidator()
    {
        RuleFor(x => x.PeriodId)
            .GreaterThan(0)
            .WithMessage("Evaluation period is required.");

        RuleFor(x => x.TemplateId)
            .GreaterThan(0)
            .WithMessage("Evaluation template is required.");

        RuleFor(x => x.EmployeeIds)
            .NotEmpty()
            .WithMessage("At least one employee is required.");

        RuleForEach(x => x.EmployeeIds)
            .GreaterThan(0)
            .WithMessage("Invalid employee ID.");
    }
}
