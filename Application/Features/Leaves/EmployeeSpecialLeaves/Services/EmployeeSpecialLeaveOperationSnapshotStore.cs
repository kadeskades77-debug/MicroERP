using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.DTOs;
using MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.Interfaces;
using MicroERP.Domin.Entities.EmployeeLeaves;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.Services;

public class EmployeeSpecialLeaveOperationSnapshotStore
    : IEmployeeSpecialLeaveOperationSnapshotStore
{
    private readonly IApplicationDbContext _context;

    public EmployeeSpecialLeaveOperationSnapshotStore(
        IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task RecordApplyAsync(
        SpecialLeaveOperationSnapshotDto snapshot,
        CancellationToken cancellationToken = default)
    {
        var exists = await _context.EmployeeSpecialLeaveOperationSnapshots
            .AnyAsync(
                x => x.SpecialLeaveId == snapshot.SpecialLeaveId,
                cancellationToken);

        if (exists)
        {
            throw new InvalidOperationException(
                $"An operation snapshot already exists for special leave {snapshot.SpecialLeaveId}.");
        }

        var entity = new EmployeeSpecialLeaveOperationSnapshot
        {
            SpecialLeaveId = snapshot.SpecialLeaveId,
            EmployeeId = snapshot.EmployeeId,
            OperationCorrelationReference = snapshot.OperationCorrelationReference,
            AppliedOn = snapshot.AppliedOn
        };

        foreach (var overlap in snapshot.Overlaps)
        {
            entity.Overlaps.Add(new EmployeeSpecialLeaveSnapshotOverlap
            {
                EmployeeLeaveId = overlap.EmployeeLeaveId,
                LeaveType = overlap.LeaveType,
                Days = overlap.Days
            });
        }

        foreach (var impact in snapshot.BalanceImpacts)
        {
            entity.BalanceImpacts.Add(new EmployeeSpecialLeaveSnapshotBalanceImpact
            {
                LeaveType = impact.LeaveType,
                Year = impact.Year,
                RestoredDays = impact.RestoredDays
            });
        }

        foreach (var cancellation in snapshot.Cancellations)
        {
            entity.Cancellations.Add(new EmployeeSpecialLeaveSnapshotCancellation
            {
                EmployeeLeaveId = cancellation.EmployeeLeaveId,
                PriorStatus = cancellation.PriorStatus,
                CancelledOn = cancellation.CancelledOn
            });
        }

        _context.EmployeeSpecialLeaveOperationSnapshots.Add(entity);
    }

    public async Task<SpecialLeaveOperationSnapshotDto?> GetAsync(
        int specialLeaveId,
        CancellationToken cancellationToken = default)
    {
        var entity = await _context.EmployeeSpecialLeaveOperationSnapshots
            .Include(x => x.Overlaps)
            .Include(x => x.BalanceImpacts)
            .Include(x => x.Cancellations)
            .FirstOrDefaultAsync(
                x => x.SpecialLeaveId == specialLeaveId,
                cancellationToken);

        if (entity == null)
        {
            return null;
        }

        return new SpecialLeaveOperationSnapshotDto
        {
            SpecialLeaveId = entity.SpecialLeaveId,
            EmployeeId = entity.EmployeeId,
            OperationCorrelationReference = entity.OperationCorrelationReference,
            AppliedOn = entity.AppliedOn,
            Overlaps = entity.Overlaps
                .Select(x => new SpecialLeaveOverlapDto
                {
                    EmployeeLeaveId = x.EmployeeLeaveId,
                    LeaveType = x.LeaveType,
                    Days = x.Days
                })
                .ToList(),
            BalanceImpacts = entity.BalanceImpacts
                .Select(x => new SpecialLeaveBalanceImpactDto
                {
                    LeaveType = x.LeaveType,
                    Year = x.Year,
                    RestoredDays = x.RestoredDays
                })
                .ToList(),
            Cancellations = entity.Cancellations
                .Select(x => new SpecialLeaveCancellationEffectDto
                {
                    EmployeeLeaveId = x.EmployeeLeaveId,
                    PriorStatus = x.PriorStatus,
                    CancelledOn = x.CancelledOn
                })
                .ToList()
        };
    }

    public async Task RecordCancellationEffectAsync(
        int specialLeaveId,
        SpecialLeaveCancellationEffectDto effect,
        CancellationToken cancellationToken = default)
    {
        var snapshot = await _context.EmployeeSpecialLeaveOperationSnapshots
            .Include(x => x.Cancellations)
            .FirstOrDefaultAsync(
                x => x.SpecialLeaveId == specialLeaveId,
                cancellationToken);

        if (snapshot == null)
        {
            throw new InvalidOperationException(
                $"No operation snapshot recorded for special leave {specialLeaveId}; " +
                "cancellation provenance requires the apply snapshot first.");
        }

        snapshot.Cancellations.Add(new EmployeeSpecialLeaveSnapshotCancellation
        {
            EmployeeLeaveId = effect.EmployeeLeaveId,
            PriorStatus = effect.PriorStatus,
            CancelledOn = effect.CancelledOn
        });
    }

    public async Task ReplaceApplyAsync(
        SpecialLeaveOperationSnapshotDto snapshot,
        CancellationToken cancellationToken = default)
    {
        var entity = await _context.EmployeeSpecialLeaveOperationSnapshots
            .Include(x => x.Overlaps)
            .Include(x => x.BalanceImpacts)
            .Include(x => x.Cancellations)
            .FirstOrDefaultAsync(
                x => x.SpecialLeaveId == snapshot.SpecialLeaveId,
                cancellationToken);

        if (entity == null)
        {
            throw new InvalidOperationException(
                $"No operation snapshot recorded for special leave {snapshot.SpecialLeaveId}; " +
                "an apply payload can only replace an existing snapshot.");
        }

        // D3: parent identity, AppliedOn and OperationCorrelationReference
        // are preserved — only the effect children are replaced.
        entity.Overlaps.Clear();
        entity.BalanceImpacts.Clear();
        entity.Cancellations.Clear();

        foreach (var overlap in snapshot.Overlaps)
        {
            entity.Overlaps.Add(new EmployeeSpecialLeaveSnapshotOverlap
            {
                EmployeeLeaveId = overlap.EmployeeLeaveId,
                LeaveType = overlap.LeaveType,
                Days = overlap.Days
            });
        }

        foreach (var impact in snapshot.BalanceImpacts)
        {
            entity.BalanceImpacts.Add(new EmployeeSpecialLeaveSnapshotBalanceImpact
            {
                LeaveType = impact.LeaveType,
                Year = impact.Year,
                RestoredDays = impact.RestoredDays
            });
        }

        foreach (var cancellation in snapshot.Cancellations)
        {
            entity.Cancellations.Add(new EmployeeSpecialLeaveSnapshotCancellation
            {
                EmployeeLeaveId = cancellation.EmployeeLeaveId,
                PriorStatus = cancellation.PriorStatus,
                CancelledOn = cancellation.CancelledOn
            });
        }
    }
}
