namespace MicroERP.Application.Features.WorkforceHistory.DTOs;

public class WorkforceHistoryDto
{
    public int Id { get; set; }
    public int Year { get; set; }
    public int Month { get; set; }
    public int EmployeeCount { get; set; }
    public bool IsActive { get; set; }
}
