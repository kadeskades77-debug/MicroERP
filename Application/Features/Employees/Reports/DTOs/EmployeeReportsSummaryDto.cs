namespace MicroERP.Application.Features.Employees.Reports.DTOs
{
    public class EmployeeReportsSummaryDto
    {
        public int TotalEmployees { get; set; }
        public int ActiveEmployees { get; set; }
        public int InactiveEmployees { get; set; }
        public List<EmployeeByDepartmentDto> ByDepartment { get; set; } = [];
    }
}
