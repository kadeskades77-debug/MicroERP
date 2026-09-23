using MicroERP.Domin.Entities.Recruitment;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MicroERP.Persistence.Configurations.Recruitment;

public class InterviewEvaluationConfiguration : IEntityTypeConfiguration<InterviewEvaluation>
{
    public void Configure(EntityTypeBuilder<InterviewEvaluation> builder)
    {
        builder.ToTable("InterviewEvaluations");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.OverallRating)
            .HasPrecision(6, 2)
            .IsRequired();

        builder.Property(x => x.Recommendation)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(x => x.TechnicalSkillsRating)
            .HasPrecision(6, 2);

        builder.Property(x => x.CommunicationRating)
            .HasPrecision(6, 2);

        builder.Property(x => x.CultureFitRating)
            .HasPrecision(6, 2);

        builder.Property(x => x.Strengths)
            .HasMaxLength(2000);

        builder.Property(x => x.Weaknesses)
            .HasMaxLength(2000);

        builder.Property(x => x.Comments)
            .HasMaxLength(2000);

        builder.Property(x => x.EvaluatedByUserId)
            .HasMaxLength(450);

        builder.Property(x => x.EvaluatedOn)
            .IsRequired();

        builder.HasOne(x => x.Interview)
            .WithOne(x => x.InterviewEvaluation)
            .HasForeignKey<InterviewEvaluation>(x => x.InterviewId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.InterviewId)
            .IsUnique();
    }
}
