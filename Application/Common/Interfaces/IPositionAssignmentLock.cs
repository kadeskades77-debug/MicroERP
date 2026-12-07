using MicroERP.Application.Common.Models;

namespace MicroERP.Application.Common.Interfaces;

public interface IPositionAssignmentLock
{
    Task<T> ExecuteAsync<T>(
        int? positionId,
        int? employeeId,
        Func<PositionLockScope, Task<T>> action,
        CancellationToken cancellationToken = default);
}
