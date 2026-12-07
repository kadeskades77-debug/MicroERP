using MicroERP.Domin.Entities.EmployeeLeaves;

namespace MicroERP.Application.Features.Leaves.LeaveCarryForwards.Interfaces;

public interface ILeaveCarryForwardQueries
{
    Task<List<EmployeeLeaveCarryForward>> GetAllAsync(
        int? statusId,
        int? sourceYear,
        int? employeeId,
        CancellationToken cancellationToken = default);


    Task<EmployeeLeaveCarryForward?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default);


    Task<List<EmployeeLeaveCarryForward>> GetByIdsAsync(
        List<int> ids,
        CancellationToken cancellationToken = default);
}
