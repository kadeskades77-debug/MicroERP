namespace MicroERP.Application.Features.EmployeeEvaluations;

public class BulkCreateEmployeeEvaluationDto
{
    public int PeriodId { get; set; }

    public int TemplateId { get; set; }

    public List<BulkCreateEmployeeEvaluationEmployeeDto> Employees { get; set; } = new();
}

public class BulkCreateEmployeeEvaluationEmployeeDto
{
    public int EmployeeId { get; set; }

    public List<CreateEmployeeEvaluationItemDto> Items { get; set; } = new();
}
