using MicroERP.Domin.Entities.Recruitment;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MicroERP.Persistence.Configurations.Recruitment;

public class InterviewConfiguration : IEntityTypeConfiguration<Interview>
{
    public void Configure(EntityTypeBuilder<Interview> builder)
    {
        builder.ToTable("Interviews");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.InterviewType)
            .HasConversion<int>()
            .IsRequired()
            .HasDefaultValue(InterviewType.Phone);

        builder.Property(x => x.InterviewerEmployeeId);

        builder.Property(x => x.ScheduledOn)
            .IsRequired();

        builder.Property(x => x.DurationMinutes)
            .IsRequired();

        builder.Property(x => x.MeetingLink)
            .HasMaxLength(1000);

        builder.Property(x => x.Location)
            .HasMaxLength(500);

        builder.Property(x => x.Status)
            .HasConversion<int>()
            .IsRequired()
            .HasDefaultValue(InterviewStatus.Scheduled);

        builder.Property(x => x.RoundNumber)
            .IsRequired()
            .HasDefaultValue(1);

        builder.Property(x => x.Notes)
            .HasMaxLength(2000);

        builder.Property(x => x.CancelReason)
            .HasMaxLength(2000);

        builder.HasOne(x => x.JobApplication)
            .WithMany(x => x.Interviews)
            .HasForeignKey(x => x.JobApplicationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.InterviewerEmployee)
            .WithMany()
            .HasForeignKey(x => x.InterviewerEmployeeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.JobApplicationId);

        builder.HasIndex(x => x.InterviewerEmployeeId);

        builder.HasIndex(x => x.Status);
    }
}
