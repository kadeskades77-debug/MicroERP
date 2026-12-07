using MicroERP.Domin.Entities.EmployeeLeaves;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MicroERP.Persistence.Configurations;

public class EmployeeSpecialLeaveOperationSnapshotConfiguration
    : IEntityTypeConfiguration<EmployeeSpecialLeaveOperationSnapshot>
{
    public void Configure(
        EntityTypeBuilder<EmployeeSpecialLeaveOperationSnapshot> builder)
    {
        builder.ToTable("EmployeeSpecialLeaveOperationSnapshots");


        builder.HasKey(x => x.Id);


        builder.Property(x => x.OperationCorrelationReference)
            .HasMaxLength(200);


        builder.Property(x => x.AppliedOn)
            .IsRequired();


        builder.HasOne(x => x.SpecialLeave)
            .WithMany()
            .HasForeignKey(x => x.SpecialLeaveId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.Employee)
            .WithMany()
            .HasForeignKey(x => x.EmployeeId)
            .OnDelete(DeleteBehavior.Restrict);


        builder.HasIndex(x => x.SpecialLeaveId)
            .IsUnique();

        builder.HasIndex(x => x.EmployeeId);
    }
}
