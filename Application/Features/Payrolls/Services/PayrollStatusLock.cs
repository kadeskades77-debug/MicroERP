using MicroERP.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.Payrolls.Services
{
    // =========================================================
    // Reads the per-period Payroll status snapshot that backs the
    // regenerate all-or-nothing rule.
    //
    // forUpdate = true additionally takes a transaction owned
    // UPDLOCK + range lock (HOLDLOCK) over every Payroll row of the
    // period, so a concurrent Approve / MarkAsPaid write is serialized
    // against the regeneration transaction that is about to delete and
    // re-insert those rows. The lock lives and dies with the ambient
    // transaction, so no explicit release call exists.
    //
    // Non SQL Server providers (e.g. the InMemory provider used by unit
    // tests) fall back to a plain filtered EF read: no row locks exist
    // there to take.
    // =========================================================
    public static class PayrollStatusLock
    {
        private const string SqlServerProviderName =
            "Microsoft.EntityFrameworkCore.SqlServer";

        public sealed class PayrollStatusRow
        {
            public int Id { get; set; }

            public int EmployeeId { get; set; }

            public int Status { get; set; }
        }

        public sealed class PayrollPeriodRow
        {
            public int Id { get; set; }

            public int Year { get; set; }

            public int Month { get; set; }

            public int Status { get; set; }
        }

        // =========================================================
        // Reads the PayrollPeriod row, optionally under the SAME
        // period-row lock Draft Recovery and Close use to serialize
        // the period status transition.
        //
        // forUpdate = true takes a transaction owned UPDLOCK +
        // HOLDLOCK over the period row. Update locks are mutually
        // exclusive with each other and with plain X updates, so two
        // participants in this protocol (Recovery, Close) - or any
        // other writer of the row - cannot interleave between the
        // status validation and the commit of the transaction that
        // took the lock. The lock lives and dies with the ambient
        // transaction.
        //
        // The IsDeleted = 0 predicate mirrors the global soft-delete
        // query filter that every EF read of this entity applies.
        //
        // Non SQL Server providers fall back to a plain filtered EF
        // read: no row locks exist there to take.
        // =========================================================
        public static async Task<PayrollPeriodRow?> ReadPeriodAsync(
            IApplicationDbContext context,
            int payrollPeriodId,
            bool forUpdate,
            CancellationToken cancellationToken)
        {
            if (forUpdate &&
                string.Equals(
                    context.Database.ProviderName,
                    SqlServerProviderName,
                    StringComparison.Ordinal))
            {
                FormattableString sql = $@"
SELECT p.Id, p.Year, p.Month, p.Status
FROM dbo.PayrollPeriods AS p WITH (UPDLOCK, HOLDLOCK)
WHERE p.Id = {payrollPeriodId}
  AND p.IsDeleted = 0";

                return await context.Database
                    .SqlQuery<PayrollPeriodRow>(sql)
                    .FirstOrDefaultAsync(cancellationToken);
            }

            return await context.PayrollPeriods
                .AsNoTracking()
                .Where(x => x.Id == payrollPeriodId)
                .Select(x => new PayrollPeriodRow
                {
                    Id = x.Id,
                    Year = x.Year,
                    Month = x.Month,
                    Status = (int)x.Status
                })
                .FirstOrDefaultAsync(cancellationToken);
        }

        public static async Task<List<PayrollStatusRow>> ReadAsync(
            IApplicationDbContext context,
            int payrollPeriodId,
            bool forUpdate,
            CancellationToken cancellationToken)
        {
            if (forUpdate &&
                string.Equals(
                    context.Database.ProviderName,
                    SqlServerProviderName,
                    StringComparison.Ordinal))
            {
                // FormattableString overload parameterizes every
                // interpolated value; the SQL text itself is constant.
                FormattableString sql = $@"
SELECT p.Id, p.EmployeeId, p.Status
FROM dbo.Payrolls AS p WITH (UPDLOCK, HOLDLOCK)
WHERE p.PayrollPeriodId = {payrollPeriodId}
  AND p.IsDeleted = 0";

                return await context.Database
                    .SqlQuery<PayrollStatusRow>(sql)
                    .ToListAsync(cancellationToken);
            }

            return await context.Payrolls
                .Where(x => x.PayrollPeriodId == payrollPeriodId)
                .Select(x => new PayrollStatusRow
                {
                    Id = x.Id,
                    EmployeeId = x.EmployeeId,
                    Status = (int)x.Status
                })
                .ToListAsync(cancellationToken);
        }
    }
}
