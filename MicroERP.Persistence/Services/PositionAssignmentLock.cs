using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Persistence.Services;

public class PositionAssignmentLock : IPositionAssignmentLock
{
    private readonly ApplicationDbContext _context;
    private readonly IUnitOfWork _unitOfWork;

    public PositionAssignmentLock(
        ApplicationDbContext context,
        IUnitOfWork unitOfWork)
    {
        _context = context;
        _unitOfWork = unitOfWork;
    }

    public async Task<T> ExecuteAsync<T>(
        int? positionId,
        int? employeeId,
        Func<PositionLockScope, Task<T>> action,
        CancellationToken cancellationToken = default)
    {
        return await _unitOfWork.ExecuteAsync(
            async () =>
            {
                var hasPosition = false;
                var lockedPositionId = 0;
                PositionAssignmentType? assignmentType = null;

                if (positionId.HasValue)
                {
                    var positionRow =
                        await _context.Database
                            .SqlQuery<PositionLockRow>(
                                $"SELECT Id, AssignmentType FROM dbo.Positions WITH (UPDLOCK, HOLDLOCK) WHERE Id = {positionId.Value} AND IsDeleted = 0")
                            .FirstOrDefaultAsync(
                                cancellationToken);

                    if (positionRow is not null)
                    {
                        hasPosition = true;
                        lockedPositionId = positionRow.Id;
                        assignmentType =
                            (PositionAssignmentType)
                                positionRow.AssignmentType;
                    }
                }

                PositionLockEmployee? employee = null;

                if (employeeId.HasValue)
                {
                    var employeeRow =
                        await _context.Database
                            .SqlQuery<EmployeeLockRow>(
                                $"SELECT Id, DepartmentId, PositionId FROM dbo.Employees WITH (UPDLOCK, HOLDLOCK) WHERE Id = {employeeId.Value} AND IsDeleted = 0")
                            .FirstOrDefaultAsync(
                                cancellationToken);

                    if (employeeRow is not null)
                    {
                        employee = new PositionLockEmployee
                        {
                            Id = employeeRow.Id,
                            DepartmentId =
                                employeeRow.DepartmentId,
                            PositionId = employeeRow.PositionId
                        };
                    }
                }

                var scope = new PositionLockScope
                {
                    HasPosition = hasPosition,
                    PositionId = lockedPositionId,
                    AssignmentType = assignmentType,
                    Employee = employee
                };

                return await action(scope);
            },
            cancellationToken);
    }

    private sealed class PositionLockRow
    {
        public int Id { get; set; }

        public int AssignmentType { get; set; }
    }

    private sealed class EmployeeLockRow
    {
        public int Id { get; set; }

        public int DepartmentId { get; set; }

        public int? PositionId { get; set; }
    }
}
