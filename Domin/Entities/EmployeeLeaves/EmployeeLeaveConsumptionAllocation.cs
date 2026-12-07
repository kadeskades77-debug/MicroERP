using MicroERP.Domin.Common;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Enums;

namespace MicroERP.Domin.Entities.EmployeeLeaves
{
    public class EmployeeLeaveConsumptionAllocation : BaseEntity
    {
        public int EmployeeLeaveId { get; set; }

        public EmployeeLeave EmployeeLeave { get; set; } = null!;

        public int EmployeeId { get; set; }

        public Employee Employee { get; set; } = null!;

        public LeaveConsumptionSource LeaveConsumptionSource { get; set; }

        public int Year { get; set; }

        public int? CarryForwardId { get; set; }

        public EmployeeLeaveCarryForward? CarryForward { get; set; }

        public int Days { get; set; }
    }
}
