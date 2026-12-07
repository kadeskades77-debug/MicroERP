using MicroERP.Domin.Entities.EmployeeLeaves;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MicroERP.Persistence.Configurations;

public class EmployeeLeaveCarryForwardConfiguration
    : IEntityTypeConfiguration<EmployeeLeaveCarryForward>
{
    public void Configure(
        EntityTypeBuilder<EmployeeLeaveCarryForward> builder)
    {
        // Q7 (Agent 1): all three principals stay Restrict — carry-forward
        // rows are historical financial records and are never cascade-deleted.
        builder.HasOne(x => x.Employee)
            .WithMany()
            .HasForeignKey(x => x.EmployeeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.ApprovedByUser)
            .WithMany()
            .HasForeignKey(x => x.ApprovedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.RejectedByUser)
            .WithMany()
            .HasForeignKey(x => x.RejectedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(x => x.LeaveType)
            .IsRequired();

        builder.Property(x => x.ApprovedByUserId)
            .HasMaxLength(450);

        builder.Property(x => x.RejectedByUserId)
            .HasMaxLength(450);

        builder.Property(x => x.RejectionReason)
            .HasMaxLength(500);

        // Q7 (Agent 2): optimistic concurrency on the mutable counter —
        // every UPDATE of ConsumedDays now carries WHERE ConsumedDays = <original>,
        // so a stale writer throws DbUpdateConcurrencyException instead of
        // silently overwriting. No schema change; no migration required.
        builder.Property(x => x.ConsumedDays)
            .IsConcurrencyToken();

        // One carry-forward row per employee/year/leave type (any status).
        // Status is deliberately NOT part of this key and is NOT a
        // concurrency token — approval/rejection transitions are handled
        // by explicit Pending guards in the service layer.
        builder.HasIndex(x => new
        {
            x.EmployeeId,
            x.SourceYear,
            x.LeaveType
        })
        .IsUnique();

        builder.HasIndex(x => x.EmployeeId);

        builder.HasIndex(x => x.Status);
    }
}
