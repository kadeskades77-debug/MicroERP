using MicroERP.Domin.Entities.Recruitment;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MicroERP.Persistence.Configurations.Recruitment;

public class ApplicationHistoryConfiguration : IEntityTypeConfiguration<ApplicationHistory>
{
    public void Configure(EntityTypeBuilder<ApplicationHistory> builder)
    {
        builder.ToTable("ApplicationHistories");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Action)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(x => x.FromStatus)
            .HasConversion<int>();

        builder.Property(x => x.ToStatus)
            .HasConversion<int>();

        builder.Property(x => x.Comment)
            .HasMaxLength(2000);

        builder.Property(x => x.ActorUserId)
            .HasMaxLength(450);

        builder.HasOne(x => x.JobApplication)
            .WithMany(x => x.ApplicationHistories)
            .HasForeignKey(x => x.JobApplicationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.JobApplicationId);
    }
}
