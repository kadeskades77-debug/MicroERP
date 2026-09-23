using FluentValidation;
using MicroERP.Application.Features.Recruitment.Reports.DTOs;

namespace MicroERP.Application.Features.Recruitment.Reports.Validators;

public class RecruitmentReportFilterDtoValidator
    : AbstractValidator<RecruitmentReportFilterDto>
{
    public RecruitmentReportFilterDtoValidator()
    {
        RuleFor(x => x.DateFrom.Value)
            .LessThanOrEqualTo(x => x.DateTo.Value)
            .When(x => x.DateFrom.HasValue && x.DateTo.HasValue)
            .WithMessage(
                "DateFrom must be less than or equal to DateTo.");
    }
}
