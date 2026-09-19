using MicroERP.Domin.Common;

namespace MicroERP.Domin.Entities.Employees;

public class WorkforceHistory : BaseEntity
{
    public int Year { get; set; }
    public int Month { get; set; }
    public int EmployeeCount { get; set; }
}
