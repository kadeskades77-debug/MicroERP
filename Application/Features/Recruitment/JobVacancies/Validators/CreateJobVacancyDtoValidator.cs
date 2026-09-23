using FluentValidation;
using MicroERP.Application.Features.Recruitment.JobVacancies.DTOs;

namespace MicroERP.Application.Features.Recruitment.JobVacancies.Validators;

public class CreateJobVacancyDtoValidator : AbstractValidator<CreateJobVacancyDto>
{
    public CreateJobVacancyDtoValidator()
    {
        RuleFor(x => x.Code)
            .NotEmpty()
            .MaximumLength(50);

        RuleFor(x => x.TitleAr)
            .NotEmpty()
            .MaximumLength(200);

        RuleFor(x => x.TitleEn)
            .NotEmpty()
            .MaximumLength(200);

        RuleFor(x => x.DescriptionAr)
            .MaximumLength(5000);

        RuleFor(x => x.DescriptionEn)
            .MaximumLength(5000);

        RuleFor(x => x.Requirements)
            .MaximumLength(5000);

        RuleFor(x => x.DepartmentId)
            .GreaterThan(0);

        RuleFor(x => x.PositionId)
            .GreaterThan(0);

        RuleFor(x => x.EmploymentType)
            .IsInEnum();

        RuleFor(x => x.NumberOfOpenings)
            .GreaterThanOrEqualTo(1);

        RuleFor(x => x.Location)
            .MaximumLength(200);

        RuleFor(x => x.MinSalary)
            .GreaterThan(0)
            .When(x => x.MinSalary.HasValue);

        RuleFor(x => x.MaxSalary)
            .GreaterThan(0)
            .When(x => x.MaxSalary.HasValue);

        RuleFor(x => x)
            .Must(x =>
                !x.MinSalary.HasValue ||
                !x.MaxSalary.HasValue ||
                x.MinSalary.Value <= x.MaxSalary.Value)
            .When(x => x.MinSalary.HasValue && x.MaxSalary.HasValue)
            .WithMessage("Minimum salary cannot be greater than maximum salary.");

        RuleFor(x => x.Notes)
            .MaximumLength(2000);
    }
}
