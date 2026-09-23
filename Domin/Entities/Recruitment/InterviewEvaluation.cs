using MicroERP.Domin.Common;
using MicroERP.Domin.Enums;

namespace MicroERP.Domin.Entities.Recruitment;

public class InterviewEvaluation : BaseEntity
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

    public string? EvaluatedByUserId { get; set; }

    public DateTime EvaluatedOn { get; set; }

    public Interview Interview { get; set; } = null!;
}
