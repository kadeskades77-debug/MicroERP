using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Recruitment.Interviews.DTOs;

public class CreateInterviewEvaluationDto
{
    public int InterviewId { get; set; }

    public decimal OverallRating { get; set; }

    public InterviewRecommendation Recommendation { get; set; }

    public decimal? TechnicalSkillsRating { get; set; }

    public decimal? CommunicationRating { get; set; }

    public decimal? CultureFitRating { get; set; }

    public string? Strengths { get; set; }

    public string? Weaknesses { get; set; }

    public string? Comments { get; set; }
}
