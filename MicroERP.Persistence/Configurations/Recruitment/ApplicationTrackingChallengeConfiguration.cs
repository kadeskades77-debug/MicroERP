using MicroERP.Domin.Entities.Recruitment;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MicroERP.Persistence.Configurations.Recruitment;

public class ApplicationTrackingChallengeConfiguration
    : IEntityTypeConfiguration<ApplicationTrackingChallenge>
{
    public void Configure(EntityTypeBuilder<ApplicationTrackingChallenge> builder)
    {
        builder.ToTable("ApplicationTrackingChallenges");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.SecretHash)
            .IsRequired()
            .HasColumnType("varbinary(32)");

        builder.Property(x => x.Salt)
            .IsRequired()
            .HasColumnType("varbinary(16)");

        builder.Property(x => x.CreatedAtUtc)
            .IsRequired();

        builder.Property(x => x.ExpiresAtUtc)
            .IsRequired();

        builder.Property(x => x.AttemptCount)
            .IsRequired()
            .HasDefaultValue(0);

        // Disposable security artifacts: must never block hard deletion of
        // the owning application row.
        builder.HasOne(x => x.JobApplication)
            .WithMany()
            .HasForeignKey(x => x.JobApplicationId)
            .OnDelete(DeleteBehavior.Cascade);

        // Challenge retrieval by application filtered on consumption/expiry
        // state. Deliberately NOT unique: active-challenge exclusivity is a
        // service-level supersede responsibility, not an index guarantee.
        builder.HasIndex(x => new
        {
            x.JobApplicationId,
            x.ConsumedAtUtc,
            x.ExpiresAtUtc
        });
    }
}
