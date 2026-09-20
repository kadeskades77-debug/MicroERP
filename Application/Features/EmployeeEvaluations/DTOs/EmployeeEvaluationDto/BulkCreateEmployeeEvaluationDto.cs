namespace MicroERP.Application.Features.EmployeeEvaluations;

public class BulkCreateEmployeeEvaluationDto
{
    public int PeriodId { get; set; }

    public int TemplateId { get; set; }

    public List<int> EmployeeIds { get; set; } = new();
}
