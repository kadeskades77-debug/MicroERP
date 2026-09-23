using MicroERP.Domin.Entities.Recruitment;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MicroERP.Persistence.Configurations.Recruitment;

public class CandidateConfiguration : IEntityTypeConfiguration<Candidate>
{
    public void Configure(EntityTypeBuilder<Candidate> builder)
    {
        builder.ToTable("Candidates");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.FullName)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(x => x.Email)
            .HasMaxLength(200);

        builder.Property(x => x.Phone)
            .HasMaxLength(20);

        builder.Property(x => x.Source)
            .HasConversion<int>()
            .IsRequired()
            .HasDefaultValue(CandidateSource.Direct);

        builder.Property(x => x.CurrentTitle)
            .HasMaxLength(200);

        builder.Property(x => x.ExpectedSalary)
            .HasColumnType("decimal(18,2)");

        builder.Property(x => x.LinkedinUrl)
            .HasMaxLength(500);

        builder.Property(x => x.PortfolioUrl)
            .HasMaxLength(500);

        builder.Property(x => x.Notes)
            .HasMaxLength(2000);

        builder.Property(x => x.UserId)
            .HasMaxLength(450);

        builder.Property(x => x.ResumeFileName)
            .HasMaxLength(255);

        builder.Property(x => x.ResumeStoredFileName)
            .HasMaxLength(255);

        builder.Property(x => x.ResumeContentType)
            .HasMaxLength(100);

        builder.HasOne(x => x.ApplicationUser)
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.Email)
            .IsUnique()
            .HasFilter("[Email] IS NOT NULL");

        builder.HasIndex(x => x.UserId);
    }
}
