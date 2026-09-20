using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.EmployeeEvaluations;

public class EvaluationCriterionDto
{
    public int Id { get; set; }
    public int TemplateId { get; set; }
    public string Name { get; set; } = null!;
    public string? Description { get; set; }
    public decimal MaxScore { get; set; }
    public decimal Weight { get; set; }
    public int SortOrder { get; set; }
    public EvaluationCriterionSource Source { get; set; }
}
