using FluentValidation;
using MicroERP.Application.Features.Recruitment.Interviews.DTOs;

namespace MicroERP.Application.Features.Recruitment.Interviews.Validators;

public class CreateInterviewEvaluationDtoValidator
    : AbstractValidator<CreateInterviewEvaluationDto>
{
    public CreateInterviewEvaluationDtoValidator()
    {
        RuleFor(x => x.InterviewId)
            .GreaterThan(0);

        RuleFor(x => x.OverallRating)
            .InclusiveBetween(1, 5);

        RuleFor(x => x.Recommendation)
            .IsInEnum();

        RuleFor(x => x.TechnicalSkillsRating)
            .InclusiveBetween(1, 5)
            .When(x => x.TechnicalSkillsRating.HasValue);

        RuleFor(x => x.CommunicationRating)
            .InclusiveBetween(1, 5)
            .When(x => x.CommunicationRating.HasValue);

        RuleFor(x => x.CultureFitRating)
            .InclusiveBetween(1, 5)
            .When(x => x.CultureFitRating.HasValue);

        RuleFor(x => x.Strengths)
            .MaximumLength(2000)
            .When(x => x.Strengths is not null);

        RuleFor(x => x.Weaknesses)
            .MaximumLength(2000)
            .When(x => x.Weaknesses is not null);

        RuleFor(x => x.Comments)
            .MaximumLength(2000)
            .When(x => x.Comments is not null);
    }
}
