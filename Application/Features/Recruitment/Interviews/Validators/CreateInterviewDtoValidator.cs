using FluentValidation;
using MicroERP.Application.Features.Recruitment.Interviews.DTOs;

namespace MicroERP.Application.Features.Recruitment.Interviews.Validators;

public class CreateInterviewDtoValidator
    : AbstractValidator<CreateInterviewDto>
{
    public CreateInterviewDtoValidator()
    {
        RuleFor(x => x.JobApplicationId)
            .GreaterThan(0);

        RuleFor(x => x.InterviewType)
            .IsInEnum();

        RuleFor(x => x.InterviewerEmployeeId)
            .GreaterThan(0);

        RuleFor(x => x.ScheduledOn)
            .Must(x => x > DateTime.UtcNow)
            .WithMessage("Scheduled date must be in the future.");

        RuleFor(x => x.DurationMinutes)
            .InclusiveBetween(1, 1440);

        RuleFor(x => x.MeetingLink)
            .MaximumLength(1000)
            .When(x => x.MeetingLink is not null);

        RuleFor(x => x.Location)
            .MaximumLength(500)
            .When(x => x.Location is not null);

        RuleFor(x => x.RoundNumber)
            .GreaterThanOrEqualTo(1);

        RuleFor(x => x.Notes)
            .MaximumLength(2000)
            .When(x => x.Notes is not null);
    }
}
