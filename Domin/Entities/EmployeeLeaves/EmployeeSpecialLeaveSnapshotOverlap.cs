using MicroERP.Domin.Common;
using MicroERP.Domin.Enums;

namespace MicroERP.Domin.Entities.EmployeeLeaves
{
    public class EmployeeSpecialLeaveSnapshotOverlap : BaseEntity
    {
        public int SnapshotId { get; set; }

        public EmployeeSpecialLeaveOperationSnapshot Snapshot { get; set; } = null!;


        public int EmployeeLeaveId { get; set; }

        public EmployeeLeave EmployeeLeave { get; set; } = null!;


        public LeaveType LeaveType { get; set; }


        public int Days { get; set; }
    }
}
