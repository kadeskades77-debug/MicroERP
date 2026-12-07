using System.Text.Json;
using MicroERP.Domin.Entities.EmployeeAttendance;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MicroERP.Persistence.Configurations;

public class OvertimeApprovalSelectionConfiguration
    : IEntityTypeConfiguration<OvertimeApprovalSelection>
{
    private static readonly JsonSerializerOptions JsonOptions = new();

    public void Configure(
        EntityTypeBuilder<OvertimeApprovalSelection> builder)
    {
        builder.ToTable("OvertimeApprovalSelections");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Token)
            .IsRequired()
            .HasMaxLength(32);

        builder.Property(x => x.UserId)
            .IsRequired()
            .HasMaxLength(450);

        builder.Property(x => x.CreatedAtUtc)
            .IsRequired();

        builder.Property(x => x.ExpiresAtUtc)
            .IsRequired();

        builder.Property(x => x.EligibleCount)
            .IsRequired();

        builder.Property(x => x.FilterJson)
            .HasColumnType("nvarchar(max)");

        var idsProperty = builder
            .Property(x => x.EmployeeOvertimeIds)
            .HasConversion(
                ids => JsonSerializer.Serialize(ids, JsonOptions),
                json => string.IsNullOrWhiteSpace(json)
                    ? new List<int>()
                    : JsonSerializer.Deserialize<List<int>>(json, JsonOptions)
                        ?? new List<int>())
            .HasColumnName("EmployeeOvertimeIds")
            .HasColumnType("nvarchar(max)")
            .IsRequired();

        idsProperty.Metadata.SetValueComparer(
            new ValueComparer<List<int>>(
                (left, right) =>
                    left != null &&
                    right != null &&
                    left.SequenceEqual(right),
                ids => ids.Aggregate(
                    0,
                    (hash, id) => HashCode.Combine(hash, id)),
                ids => ids.ToList()));

        builder.HasIndex(x => x.Token)
            .IsUnique();

        builder.HasIndex(x => new
        {
            x.UserId,
            x.ExpiresAtUtc
        });

        builder.HasIndex(x => x.ExpiresAtUtc);
    }
}
