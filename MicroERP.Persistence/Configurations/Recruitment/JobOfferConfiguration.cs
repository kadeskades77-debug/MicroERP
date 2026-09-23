using MicroERP.Domin.Entities.Recruitment;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MicroERP.Persistence.Configurations.Recruitment;

public class JobOfferConfiguration : IEntityTypeConfiguration<JobOffer>
{
    public void Configure(EntityTypeBuilder<JobOffer> builder)
    {
        builder.ToTable("JobOffers");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Salary)
            .HasColumnType("decimal(18,2)")
            .IsRequired();

        builder.Property(x => x.StartDate)
            .IsRequired();

        builder.Property(x => x.Benefits)
            .HasMaxLength(2000);

        builder.Property(x => x.TermsNotes)
            .HasMaxLength(2000);

        builder.Property(x => x.Status)
            .HasConversion<int>()
            .IsRequired()
            .HasDefaultValue(OfferStatus.Draft);

        builder.Property(x => x.SentByUserId)
            .HasMaxLength(450);

        builder.Property(x => x.DecisionByUserId)
            .HasMaxLength(450);

        builder.Property(x => x.DecisionNotes)
            .HasMaxLength(2000);

        builder.HasOne(x => x.JobApplication)
            .WithMany(x => x.JobOffers)
            .HasForeignKey(x => x.JobApplicationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.JobApplicationId);

        builder.HasIndex(x => x.Status);
    }
}
