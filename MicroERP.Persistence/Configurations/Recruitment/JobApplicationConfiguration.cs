using MicroERP.Domin.Entities.Recruitment;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MicroERP.Persistence.Configurations.Recruitment;

public class JobApplicationConfiguration : IEntityTypeConfiguration<JobApplication>
{
    public void Configure(EntityTypeBuilder<JobApplication> builder)
    {
        builder.ToTable("JobApplications");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Status)
            .HasConversion<int>()
            .IsRequired()
            .HasDefaultValue(ApplicationStatus.Submitted);

        builder.Property(x => x.AppliedOn)
            .IsRequired();

        builder.Property(x => x.CoverLetter)
            .HasMaxLength(5000);

        builder.Property(x => x.Reference)
            .HasMaxLength(32);

        builder.Property(x => x.ScreeningResult)
            .HasConversion<int>()
            .IsRequired()
            .HasDefaultValue(ScreeningResult.None);

        builder.Property(x => x.ScreeningNotes)
            .HasMaxLength(2000);

        builder.Property(x => x.ScreenedByUserId)
            .HasMaxLength(450);

        builder.Property(x => x.RejectionReason)
            .HasMaxLength(2000);

        builder.Property(x => x.RejectedByUserId)
            .HasMaxLength(450);

        builder.Property(x => x.HireSalary)
            .HasColumnType("decimal(18,2)");

        builder.HasOne(x => x.JobVacancy)
            .WithMany(x => x.JobApplications)
            .HasForeignKey(x => x.JobVacancyId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Candidate)
            .WithMany(x => x.JobApplications)
            .HasForeignKey(x => x.CandidateId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.HiredEmployee)
            .WithMany()
            .HasForeignKey(x => x.HiredEmployeeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new
        {
            x.JobVacancyId,
            x.CandidateId
        })
        .IsUnique();

        builder.HasIndex(x => x.Status);

        builder.HasIndex(x => x.CandidateId)
            .IsUnique()
            .HasFilter("[Status] = 5");

        builder.HasIndex(x => x.Reference)
            .IsUnique()
            .HasFilter("[Reference] IS NOT NULL");
    }
}
