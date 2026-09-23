using MicroERP.Domin.Entities.Recruitment;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MicroERP.Persistence.Configurations.Recruitment;

public class JobVacancyConfiguration : IEntityTypeConfiguration<JobVacancy>
{
    public void Configure(EntityTypeBuilder<JobVacancy> builder)
    {
        builder.ToTable("JobVacancies");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Code)
            .IsRequired()
            .HasMaxLength(50);

        builder.Property(x => x.TitleAr)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(x => x.TitleEn)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(x => x.DescriptionAr)
            .HasMaxLength(5000);

        builder.Property(x => x.DescriptionEn)
            .HasMaxLength(5000);

        builder.Property(x => x.Requirements)
            .HasMaxLength(5000);

        builder.Property(x => x.EmploymentType)
            .HasConversion<int>()
            .IsRequired()
            .HasDefaultValue(EmploymentType.FullTime);

        builder.Property(x => x.NumberOfOpenings)
            .IsRequired()
            .HasDefaultValue(1);

        builder.Property(x => x.Location)
            .HasMaxLength(200);

        builder.Property(x => x.MinSalary)
            .HasColumnType("decimal(18,2)");

        builder.Property(x => x.MaxSalary)
            .HasColumnType("decimal(18,2)");

        builder.Property(x => x.Status)
            .HasConversion<int>()
            .IsRequired()
            .HasDefaultValue(VacancyStatus.Draft);

        builder.Property(x => x.RejectionNotes)
            .HasMaxLength(2000);

        builder.Property(x => x.Notes)
            .HasMaxLength(2000);

        builder.HasOne(x => x.Department)
            .WithMany()
            .HasForeignKey(x => x.DepartmentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Position)
            .WithMany()
            .HasForeignKey(x => x.PositionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.HiringManagerEmployee)
            .WithMany()
            .HasForeignKey(x => x.HiringManagerEmployeeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.RecruiterEmployee)
            .WithMany()
            .HasForeignKey(x => x.RecruiterEmployeeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Ignore(x => x.JobOffers);

        builder.HasIndex(x => x.Code)
            .IsUnique();

        builder.HasIndex(x => x.Status);

        builder.HasIndex(x => x.DepartmentId);

        builder.HasIndex(x => x.PositionId);

        builder.HasIndex(x => x.HiringManagerEmployeeId);

        builder.HasIndex(x => x.RecruiterEmployeeId);
    }
}
