using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.Interfaces;
using MicroERP.Domin.Entities.EmployeeAttendance;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.Services;

public class OvertimeApprovalSelectionCleanupService
    : IOvertimeApprovalSelectionCleanupService
{
    public const int RetentionDays = 1;

    public const int BatchSize = 500;

    private readonly IApplicationDbContext _context;

    private readonly ILogger<OvertimeApprovalSelectionCleanupService>
        _logger;

    public OvertimeApprovalSelectionCleanupService(
        IApplicationDbContext context,
        ILogger<OvertimeApprovalSelectionCleanupService> logger)
    {
        _context = context;
        _logger = logger;
    }

    public async Task<int> CleanupExpiredSelectionsAsync(
        CancellationToken cancellationToken = default)
    {
        var cutoff = DateTime.UtcNow.AddDays(-RetentionDays);
        var totalDeleted = 0;

        while (!cancellationToken.IsCancellationRequested)
        {
            var ids = await _context
                .OvertimeApprovalSelections
                .IgnoreQueryFilters()
                .Where(x => x.ExpiresAtUtc < cutoff)
                .OrderBy(x => x.Id)
                .Select(x => x.Id)
                .Take(BatchSize)
                .ToListAsync(cancellationToken);

            if (ids.Count == 0)
            {
                break;
            }

            var batch = await _context
                .OvertimeApprovalSelections
                .IgnoreQueryFilters()
                .Where(x => ids.Contains(x.Id))
                .ToListAsync(cancellationToken);

            _context.OvertimeApprovalSelections.RemoveRange(batch);

            totalDeleted += await _context.SaveChangesAsync(
                cancellationToken);

            if (ids.Count < BatchSize)
            {
                break;
            }
        }

        _logger.LogInformation(
            "Overtime approval selection cleanup removed {Count} record(s) " +
            "past the {RetentionDays}-day retention window.",
            totalDeleted,
            RetentionDays);

        return totalDeleted;
    }
}
