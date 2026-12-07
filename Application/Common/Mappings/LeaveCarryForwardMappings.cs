using MicroERP.Application.Features.Leaves.LeaveCarryForwards.DTOs;
using MicroERP.Domin.Entities.EmployeeLeaves;

namespace MicroERP.Application.Common.Mappings;

public static class LeaveCarryForwardMappings
{
    public static CarryForwardDto ToDto(
        this EmployeeLeaveCarryForward carryForward)
    {
        return new CarryForwardDto
        {
            Id = carryForward.Id,

            EmployeeId = carryForward.EmployeeId,

            EmployeeName = carryForward.Employee.User.FullName,

            LeaveTypeId = (int)carryForward.LeaveType,

            LeaveType = carryForward.LeaveType.ToString(),

            SourceYear = carryForward.SourceYear,

            TargetYear = carryForward.ValidFrom.Year,

            EligibleDays = carryForward.EligibleDays,

            StatusId = (int)carryForward.Status,

            Status = carryForward.Status.ToString(),

            ApprovedDays = carryForward.ApprovedDays,

            ConsumedDays = carryForward.ConsumedDays,

            ExpiredDays = carryForward.ExpiredDays,

            RemainingDays = carryForward.RemainingDays,

            ValidFrom = carryForward.ValidFrom,

            ValidTo = carryForward.ValidTo,

            IsExpired = carryForward.ValidTo <
                DateOnly.FromDateTime(DateTime.UtcNow),

            ApprovedByUserId = carryForward.ApprovedByUserId,

            ApprovedOn = carryForward.ApprovedOn,

            RejectedByUserId = carryForward.RejectedByUserId,

            RejectedOn = carryForward.RejectedOn,

            RejectionReason = carryForward.RejectionReason,

            ExpiredOn = carryForward.ExpiredOn,

            CreatedOn = carryForward.CreatedOn
        };
    }
}
