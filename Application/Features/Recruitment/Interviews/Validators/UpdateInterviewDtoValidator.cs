using FluentValidation;
using MicroERP.Application.Features.Recruitment.Interviews.DTOs;

namespace MicroERP.Application.Features.Recruitment.Interviews.Validators;

public class UpdateInterviewDtoValidator
    : AbstractValidator<UpdateInterviewDto>
{
    public UpdateInterviewDtoValidator()
    {
        RuleFor(x => x.InterviewType)
            .IsInEnum()
            .When(x => x.InterviewType.HasValue);

        RuleFor(x => x.InterviewerEmployeeId)
            .GreaterThan(0)
            .When(x => x.InterviewerEmployeeId.HasValue);

        RuleFor(x => x.ScheduledOn)
            .Must(x => !x.HasValue || x.Value > DateTime.UtcNow)
            .WithMessage("Scheduled date must be in the future.");

        RuleFor(x => x.DurationMinutes)
            .InclusiveBetween(1, 1440)
            .When(x => x.DurationMinutes.HasValue);

        RuleFor(x => x.MeetingLink)
            .MaximumLength(1000)
            .When(x => x.MeetingLink is not null);

        RuleFor(x => x.Location)
            .MaximumLength(500)
            .When(x => x.Location is not null);

        RuleFor(x => x.RoundNumber)
            .GreaterThanOrEqualTo(1)
            .When(x => x.RoundNumber.HasValue);

        RuleFor(x => x.Notes)
            .MaximumLength(2000)
            .When(x => x.Notes is not null);
    }
}
