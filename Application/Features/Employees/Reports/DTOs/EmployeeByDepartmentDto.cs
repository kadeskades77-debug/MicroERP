namespace MicroERP.Application.Features.Employees.Reports.DTOs
{
    public class EmployeeByDepartmentDto
    {
        public int DepartmentId { get; set; }
        public string DepartmentName { get; set; } = string.Empty;
        public string DepartmentNameAr { get; set; } = string.Empty;
        public int EmployeeCount { get; set; }
    }
}
