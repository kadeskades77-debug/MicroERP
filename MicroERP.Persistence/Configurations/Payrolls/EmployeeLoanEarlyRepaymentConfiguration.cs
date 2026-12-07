

using MicroERP.Domin.Entities.Payrolls;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MicroERP.Persistence.Configurations.Payrolls
{
    // G6 (AD-10/AD-21): early-repayment approval records.
    public class EmployeeLoanEarlyRepaymentConfiguration
        : IEntityTypeConfiguration<EmployeeLoanEarlyRepayment>
    {
        public void Configure(
            EntityTypeBuilder<EmployeeLoanEarlyRepayment> builder)
        {
            builder.ToTable("EmployeeLoanEarlyRepayments");

            builder.HasKey(x => x.Id);


            // =========================================================
            // Amount (e - positive whole integer, AD-15)
            // =========================================================

            builder.Property(x => x.Amount)
                .HasPrecision(18, 2);


            // =========================================================
            // Status (minimal Pending -> Approved machine, AD-10)
            // =========================================================

            builder.Property(x => x.Status)
                .IsRequired();


            // =========================================================
            // Employee Loan
            // =========================================================

            builder.HasOne(x => x.EmployeeLoan)
                .WithMany()
                .HasForeignKey(x => x.EmployeeLoanId)
                .OnDelete(DeleteBehavior.Cascade);


            // =========================================================
            // Approving User
            // =========================================================

            builder.HasOne(x => x.ApprovedByUser)
                .WithMany()
                .HasForeignKey(x => x.ApprovedByUserId)
                .OnDelete(DeleteBehavior.Restrict);


            // =========================================================
            // Indexes
            // =========================================================

            builder.HasIndex(x => new
            {
                x.EmployeeLoanId,
                x.Status
            });

            builder.HasIndex(x => x.ApprovedByUserId);
        }
    }
}
