using MicroERP.Domin.Common;
using MicroERP.Domin.Enums;

namespace MicroERP.Domin.Entities.EmployeeLeaves
{
    public class EmployeeSpecialLeaveSnapshotBalanceImpact : BaseEntity
    {
        public int SnapshotId { get; set; }

        public EmployeeSpecialLeaveOperationSnapshot Snapshot { get; set; } = null!;


        public LeaveType LeaveType { get; set; }


        public int Year { get; set; }


        public int RestoredDays { get; set; }
    }
}
