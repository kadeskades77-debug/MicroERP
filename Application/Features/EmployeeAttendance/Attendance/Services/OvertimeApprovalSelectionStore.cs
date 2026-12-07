using System.Text.Json;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs.Overtime;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.Interfaces;
using MicroERP.Domin.Entities.EmployeeAttendance;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.Services;

public class OvertimeApprovalSelectionStore
    : IOvertimeApprovalSelectionStore
{
    public const int ExpiryMinutes = 30;

    private static readonly JsonSerializerOptions JsonOptions = new();

    private readonly IApplicationDbContext _context;

    public OvertimeApprovalSelectionStore(
        IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<OvertimeApprovalSelection> CreateAsync(
        string userId,
        IReadOnlyList<int> employeeOvertimeIds,
        OvertimeReportFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;

        var selection = new OvertimeApprovalSelection
        {
            Token = Guid.NewGuid().ToString("N"),
            UserId = userId,
            CreatedAtUtc = now,
            ExpiresAtUtc = now.AddMinutes(ExpiryMinutes),
            EligibleCount = employeeOvertimeIds.Count,
            EmployeeOvertimeIds = employeeOvertimeIds.ToList(),
            FilterJson = JsonSerializer.Serialize(filter, JsonOptions)
        };

        // Creating a snapshot never invalidates another one: every active
        // token remains independently valid until it expires or is consumed.
        _context.OvertimeApprovalSelections.Add(selection);

        await _context.SaveChangesAsync(cancellationToken);

        return selection;
    }

    public async Task<OvertimeApprovalSelection?> GetAsync(
        string token,
        string userId,
        CancellationToken cancellationToken = default)
    {
        return await _context.OvertimeApprovalSelections
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.Token == token && x.UserId == userId,
                cancellationToken);
    }

    public async Task<bool> ClaimAsync(
        string token,
        string userId,
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        if (_context.Database.IsRelational())
        {
            var claimed = await _context.OvertimeApprovalSelections
                .Where(x =>
                    x.Token == token &&
                    x.UserId == userId &&
                    x.ConsumedAtUtc == null &&
                    x.ExpiresAtUtc > nowUtc)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(
                        x => x.ConsumedAtUtc,
                        nowUtc),
                    cancellationToken);

            return claimed > 0;
        }

        // InMemory has no set-based ExecuteUpdate; this fallback keeps the
        // claim semantics testable without weakening the relational path.
        var selection = await _context.OvertimeApprovalSelections
            .FirstOrDefaultAsync(
                x =>
                    x.Token == token &&
                    x.UserId == userId &&
                    x.ConsumedAtUtc == null &&
                    x.ExpiresAtUtc > nowUtc,
                cancellationToken);

        if (selection == null)
        {
            return false;
        }

        selection.ConsumedAtUtc = nowUtc;

        await _context.SaveChangesAsync(cancellationToken);

        return true;
    }

    public async Task<bool> DeleteAsync(
        string token,
        string userId,
        CancellationToken cancellationToken = default)
    {
        var selection = await _context.OvertimeApprovalSelections
            .FirstOrDefaultAsync(
                x => x.Token == token && x.UserId == userId,
                cancellationToken);

        if (selection == null)
        {
            return false;
        }

        _context.OvertimeApprovalSelections.Remove(selection);

        await _context.SaveChangesAsync(cancellationToken);

        return true;
    }
}
