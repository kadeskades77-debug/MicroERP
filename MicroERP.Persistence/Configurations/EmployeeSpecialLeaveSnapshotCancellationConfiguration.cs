using MicroERP.Domin.Entities.EmployeeLeaves;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MicroERP.Persistence.Configurations;

public class EmployeeSpecialLeaveSnapshotCancellationConfiguration
    : IEntityTypeConfiguration<EmployeeSpecialLeaveSnapshotCancellation>
{
    public void Configure(
        EntityTypeBuilder<EmployeeSpecialLeaveSnapshotCancellation> builder)
    {
        builder.ToTable("EmployeeSpecialLeaveSnapshotCancellations");


        builder.HasKey(x => x.Id);


        builder.Property(x => x.PriorStatus)
            .IsRequired();

        builder.Property(x => x.CancelledOn)
            .IsRequired();


        builder.HasOne(x => x.Snapshot)
            .WithMany(x => x.Cancellations)
            .HasForeignKey(x => x.SnapshotId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.EmployeeLeave)
            .WithMany()
            .HasForeignKey(x => x.EmployeeLeaveId)
            .OnDelete(DeleteBehavior.Restrict);


        builder.HasIndex(x => x.SnapshotId);

        builder.HasIndex(x => new
        {
            x.SnapshotId,
            x.EmployeeLeaveId
        });
    }
}
