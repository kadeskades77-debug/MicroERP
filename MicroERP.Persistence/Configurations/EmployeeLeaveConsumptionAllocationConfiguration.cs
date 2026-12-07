using MicroERP.Domin.Entities.EmployeeLeaves;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MicroERP.Persistence.Configurations;

public class EmployeeLeaveConsumptionAllocationConfiguration
    : IEntityTypeConfiguration<EmployeeLeaveConsumptionAllocation>
{
    public void Configure(
        EntityTypeBuilder<EmployeeLeaveConsumptionAllocation> builder)
    {
        // Q7 (Agent 1): allocation rows are historical records — never
        // cascade-deleted with their principals.
        builder.HasOne(x => x.EmployeeLeave)
            .WithMany()
            .HasForeignKey(x => x.EmployeeLeaveId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Employee)
            .WithMany()
            .HasForeignKey(x => x.EmployeeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.CarryForward)
            .WithMany(x => x.Allocations)
            .HasForeignKey(x => x.CarryForwardId)
            .OnDelete(DeleteBehavior.Restrict);

        // NOTE (SQL Server): a UNIQUE index treats NULLs as distinct, so
        // multiple Balance rows (CarryForwardId = NULL) do NOT collide.
        // The "at most one Balance allocation per leave per year" invariant
        // is enforced service-side by Agent 2's leave consumption allocator,
        // not by this index. CarryForwardId NOT NULL rows are strictly unique.
        builder.HasIndex(x => new
        {
            x.EmployeeLeaveId,
            x.LeaveConsumptionSource,
            x.Year,
            x.CarryForwardId
        })
        .IsUnique();

        builder.HasIndex(x => x.CarryForwardId);

        builder.HasIndex(x => x.EmployeeLeaveId);
    }
}
