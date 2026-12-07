
using MicroERP.Application.Common.Interfaces;
using MicroERP.Domin.Entities.Policies;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Persistence.Seed
{
    public static class PayrollPolicySeeder
    {
        // resetExisting = true (Development): historical behaviour — wipe
        // the table and reseed a default policy on every start.
        // resetExisting = false (production): insert a default policy only
        // when no active policy exists; never delete or reseed configured
        // policies.
        public static async Task Seed(
            IApplicationDbContext context,
            bool resetExisting = true)
        {
            var policies =
                await context.PayrollPolicys
                .AsNoTracking()
                .IgnoreQueryFilters()
                .ToListAsync();

            var existing =
                policies.FirstOrDefault(x => !x.IsDeleted && x.IsDefault)
                ?? policies.FirstOrDefault(x => !x.IsDeleted)
                ?? policies.FirstOrDefault();

            if (!resetExisting &&
                existing is { IsDeleted: false })
            {
                // An active payroll policy is already configured.
                return;
            }

            var policy =
                new PayrollPolicy
                {
                    Name = existing?.Name ?? "Default Payroll Policy",

                    // عدد أيام العمل بالشهر
                    WorkingDays = existing?.WorkingDays ?? 26,

                    // عدد دقائق العمل اليومية (8 ساعات)
                    WorkingMinutesPerDay = existing?.WorkingMinutesPerDay ?? 8 * 60,

                    // الوقت الضائع المسموح به شهريًا (60 دقيقة)
                    MonthlyFreeMinutes = existing?.MonthlyFreeMinutes ?? 60,

                    // ==========================
                    // سياسة الغياب
                    // ==========================

                    // كل يوم غياب يخصم 3 أيام
                    AbsentDeductionFactor = existing?.AbsentDeductionFactor ?? 3m,

                    // ==========================
                    // سياسة نصف الدوام
                    // ==========================

                    EnablePartialAttendanceDeduction = existing?.EnablePartialAttendanceDeduction ?? true,

                    PartialAttendanceCalculationType =
                        existing?.PartialAttendanceCalculationType
                        ?? PartialAttendanceCalculationType.ByPercentage,

                    // بإذن
                    PartialAttendanceWithPermissionPercentage = 50.00m,

                    // بدون إذن
                    PartialAttendanceWithoutPermissionPercentage = 75.00m,

                    // ByDay factors (inactive while calculation type is ByPercentage)
                    PartialAttendanceWithPermissionDeductionFactor = 0.50m,
                    PartialAttendanceWithoutPermissionDeductionFactor = 0.75m,

                    // السياسة الافتراضية
                    IsDefault = existing?.IsDefault ?? true,

                    IsActive = existing?.IsActive ?? true
                };

            await using var transaction =
                await context.Database.BeginTransactionAsync();

            try
            {
                if (resetExisting)
                {
                    await context.Database.ExecuteSqlRawAsync(
                        "DELETE FROM dbo.PayrollPolicies;");

                    await context.Database.ExecuteSqlRawAsync(
                        "DBCC CHECKIDENT ('dbo.PayrollPolicies', RESEED, 0);");
                }

                await context.PayrollPolicys
                    .AddAsync(policy);

                await context.SaveChangesAsync();

                await transaction.CommitAsync();
            }
            catch
            {
                await transaction.RollbackAsync();

                throw;
            }
        }
     }
}
