using MicroERP.Domin.Entities.Employees;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MicroERP.Persistence.Configurations.EmployeeConfigurations;

public class WorkforceHistoryConfiguration
    : IEntityTypeConfiguration<WorkforceHistory>
{
    public void Configure(
        EntityTypeBuilder<WorkforceHistory> builder)
    {
        builder.ToTable("WorkforceHistories");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Year)
            .IsRequired();

        builder.Property(x => x.Month)
            .IsRequired();

        builder.Property(x => x.EmployeeCount)
            .IsRequired();

        builder.HasIndex(x => new { x.Year, x.Month })
            .IsUnique();
    }
}
