using MicroERP.Domin.Common;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;

namespace MicroERP.Domin.Entities.EmployeeLeaves
{
    public class EmployeeLeaveCarryForward : BaseEntity
    {
        public int EmployeeId { get; set; }

        public Employee Employee { get; set; } = null!;

        public LeaveType LeaveType { get; set; }

        public int SourceYear { get; set; }

        public int EligibleDays { get; set; }

        public CarryForwardStatus Status { get; set; } = CarryForwardStatus.Pending;

        public int? ApprovedDays { get; set; }

        public string? ApprovedByUserId { get; set; }

        public ApplicationUser? ApprovedByUser { get; set; }

        public DateTime? ApprovedOn { get; set; }

        public string? RejectedByUserId { get; set; }

        public ApplicationUser? RejectedByUser { get; set; }

        public DateTime? RejectedOn { get; set; }

        public string? RejectionReason { get; set; }

        public DateOnly ValidFrom { get; set; }

        public DateOnly ValidTo { get; set; }

        public DateTime? ExpiredOn { get; set; }

        public int ExpiredDays { get; set; }

        public int ConsumedDays { get; set; }

        public int RemainingDays =>
            Math.Max(0, (ApprovedDays ?? 0) - ConsumedDays - ExpiredDays);

        public ICollection<EmployeeLeaveConsumptionAllocation> Allocations { get; set; } =
            new List<EmployeeLeaveConsumptionAllocation>();
    }
}
