using MicroERP.Domin.Entities.EmployeeLeaves;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MicroERP.Persistence.Configurations;

public class EmployeeLeaveBalanceConfiguration
    : IEntityTypeConfiguration<EmployeeLeaveBalance>
{
    public void Configure(
        EntityTypeBuilder<EmployeeLeaveBalance> builder)
    {
        builder.HasOne(x => x.Employee)
            .WithMany(x => x.LeaveBalances)
            .HasForeignKey(x => x.EmployeeId)
            .OnDelete(DeleteBehavior.Restrict);


        builder.Property(x => x.LeaveType)
            .IsRequired();

        // Q6 (Agent 2): optimistic concurrency on the mutable counter —
        // every UPDATE of UsedDays now carries WHERE UsedDays = <original>,
        // so a stale writer throws DbUpdateConcurrencyException instead of
        // silently overwriting. No schema change; no migration required.
        builder.Property(x => x.UsedDays)
            .IsConcurrencyToken();


        builder.HasIndex(x => new
        {
            x.EmployeeId,
            x.Year,
            x.LeaveType
        })
        .IsUnique();
    }
}