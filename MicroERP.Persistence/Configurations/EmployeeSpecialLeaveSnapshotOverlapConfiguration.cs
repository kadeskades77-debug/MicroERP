using MicroERP.Domin.Entities.EmployeeLeaves;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MicroERP.Persistence.Configurations;

public class EmployeeSpecialLeaveSnapshotOverlapConfiguration
    : IEntityTypeConfiguration<EmployeeSpecialLeaveSnapshotOverlap>
{
    public void Configure(
        EntityTypeBuilder<EmployeeSpecialLeaveSnapshotOverlap> builder)
    {
        builder.ToTable("EmployeeSpecialLeaveSnapshotOverlaps");


        builder.HasKey(x => x.Id);


        builder.Property(x => x.LeaveType)
            .IsRequired();

        builder.Property(x => x.Days)
            .IsRequired();


        builder.HasOne(x => x.Snapshot)
            .WithMany(x => x.Overlaps)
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
            x.EmployeeLeaveId,
            x.LeaveType
        });
    }
}
