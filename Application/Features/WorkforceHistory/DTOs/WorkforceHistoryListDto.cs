namespace MicroERP.Application.Features.WorkforceHistory.DTOs;

public class WorkforceHistoryListDto
{
    public int Id { get; set; }
    public int Year { get; set; }
    public int Month { get; set; }
    public int EmployeeCount { get; set; }
    public bool IsActive { get; set; }
}
