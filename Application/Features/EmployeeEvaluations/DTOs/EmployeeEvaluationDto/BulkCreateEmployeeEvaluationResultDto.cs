namespace MicroERP.Application.Features.EmployeeEvaluations;

public class BulkCreateEmployeeEvaluationResultDto
{
    public int PeriodId { get; set; }

    public string PeriodName { get; set; } = null!;

    public int TemplateId { get; set; }

    public string TemplateName { get; set; } = null!;

    public int TotalRequested { get; set; }

    public int CreatedCount { get; set; }

    public int SkippedCount { get; set; }

    public List<BulkCreateEmployeeEvaluationItemResultDto> Created { get; set; } = new();

    public List<BulkCreateEmployeeEvaluationItemResultDto> Skipped { get; set; } = new();
}

public class BulkCreateEmployeeEvaluationItemResultDto
{
    public int EmployeeId { get; set; }

    public string EmployeeName { get; set; } = null!;

    public int? EvaluationId { get; set; }

    public string Reason { get; set; } = null!;
}
