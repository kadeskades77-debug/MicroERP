using MicroERP.Domin.Common;
using MicroERP.Domin.Entities.Employees;

namespace MicroERP.Domin.Entities.EmployeeLeaves
{
    public class EmployeeSpecialLeaveOperationSnapshot : BaseEntity
    {
        public int SpecialLeaveId { get; set; }

        public EmployeeSpecialLeave SpecialLeave { get; set; } = null!;


        public int EmployeeId { get; set; }

        public Employee Employee { get; set; } = null!;


        public string? OperationCorrelationReference { get; set; }


        public DateTime AppliedOn { get; set; }


        public ICollection<EmployeeSpecialLeaveSnapshotOverlap> Overlaps { get; set; }
            = new List<EmployeeSpecialLeaveSnapshotOverlap>();

        public ICollection<EmployeeSpecialLeaveSnapshotBalanceImpact> BalanceImpacts { get; set; }
            = new List<EmployeeSpecialLeaveSnapshotBalanceImpact>();

        public ICollection<EmployeeSpecialLeaveSnapshotCancellation> Cancellations { get; set; }
            = new List<EmployeeSpecialLeaveSnapshotCancellation>();
    }
}
