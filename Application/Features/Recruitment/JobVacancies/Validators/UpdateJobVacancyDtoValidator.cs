using FluentValidation;
using MicroERP.Application.Features.Recruitment.JobVacancies.DTOs;

namespace MicroERP.Application.Features.Recruitment.JobVacancies.Validators;

public class UpdateJobVacancyDtoValidator : AbstractValidator<UpdateJobVacancyDto>
{
    public UpdateJobVacancyDtoValidator()
    {
        RuleFor(x => x.Code)
            .MaximumLength(50)
            .When(x => x.Code is not null);

        RuleFor(x => x.TitleAr)
            .MaximumLength(200)
            .When(x => x.TitleAr is not null);

        RuleFor(x => x.TitleEn)
            .MaximumLength(200)
            .When(x => x.TitleEn is not null);

        RuleFor(x => x.DescriptionAr)
            .MaximumLength(5000)
            .When(x => x.DescriptionAr is not null);

        RuleFor(x => x.DescriptionEn)
            .MaximumLength(5000)
            .When(x => x.DescriptionEn is not null);

        RuleFor(x => x.Requirements)
            .MaximumLength(5000)
            .When(x => x.Requirements is not null);

        RuleFor(x => x.DepartmentId)
            .GreaterThan(0)
            .When(x => x.DepartmentId.HasValue);

        RuleFor(x => x.PositionId)
            .GreaterThan(0)
            .When(x => x.PositionId.HasValue);

        RuleFor(x => x.EmploymentType)
            .IsInEnum()
            .When(x => x.EmploymentType.HasValue);

        RuleFor(x => x.NumberOfOpenings)
            .GreaterThanOrEqualTo(1)
            .When(x => x.NumberOfOpenings.HasValue);

        RuleFor(x => x.Location)
            .MaximumLength(200)
            .When(x => x.Location is not null);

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
            .MaximumLength(2000)
            .When(x => x.Notes is not null);
    }
}
