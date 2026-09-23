using FluentValidation;
using MicroERP.Application.Features.Recruitment.Interviews.DTOs;

namespace MicroERP.Application.Features.Recruitment.Interviews.Validators;

public class RescheduleInterviewDtoValidator
    : AbstractValidator<RescheduleInterviewDto>
{
    public RescheduleInterviewDtoValidator()
    {
        RuleFor(x => x.ScheduledOn)
            .Must(x => x > DateTime.UtcNow)
            .WithMessage("Scheduled date must be in the future.");
    }
}
