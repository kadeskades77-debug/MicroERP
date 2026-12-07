using MicroERP.Domin.Entities.EmployeeLeaves;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MicroERP.Persistence.Configurations;

public class EmployeeSpecialLeaveSnapshotBalanceImpactConfiguration
    : IEntityTypeConfiguration<EmployeeSpecialLeaveSnapshotBalanceImpact>
{
    public void Configure(
        EntityTypeBuilder<EmployeeSpecialLeaveSnapshotBalanceImpact> builder)
    {
        builder.ToTable("EmployeeSpecialLeaveSnapshotBalanceImpacts");


        builder.HasKey(x => x.Id);


        builder.Property(x => x.LeaveType)
            .IsRequired();

        builder.Property(x => x.Year)
            .IsRequired();

        builder.Property(x => x.RestoredDays)
            .IsRequired();


        builder.HasOne(x => x.Snapshot)
            .WithMany(x => x.BalanceImpacts)
            .HasForeignKey(x => x.SnapshotId)
            .OnDelete(DeleteBehavior.Cascade);


        builder.HasIndex(x => x.SnapshotId);

        builder.HasIndex(x => new
        {
            x.SnapshotId,
            x.LeaveType,
            x.Year
        });
    }
}
