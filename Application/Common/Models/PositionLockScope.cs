using MicroERP.Domin.Enums;

namespace MicroERP.Application.Common.Models;

public sealed class PositionLockScope
{
    public bool HasPosition { get; init; }

    public int PositionId { get; init; }

    public PositionAssignmentType? AssignmentType { get; init; }

    public PositionLockEmployee? Employee { get; init; }
}

public sealed class PositionLockEmployee
{
    public int Id { get; init; }

    public int DepartmentId { get; init; }

    public int? PositionId { get; init; }
}
