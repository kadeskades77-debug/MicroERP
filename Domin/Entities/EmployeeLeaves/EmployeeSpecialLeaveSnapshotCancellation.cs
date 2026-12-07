using MicroERP.Domin.Common;
using MicroERP.Domin.Enums;

namespace MicroERP.Domin.Entities.EmployeeLeaves
{
    public class EmployeeSpecialLeaveSnapshotCancellation : BaseEntity
    {
        public int SnapshotId { get; set; }

        public EmployeeSpecialLeaveOperationSnapshot Snapshot { get; set; } = null!;


        public int EmployeeLeaveId { get; set; }

        public EmployeeLeave EmployeeLeave { get; set; } = null!;


        public LeaveStatus PriorStatus { get; set; }


        public DateTime CancelledOn { get; set; }
    }
}
