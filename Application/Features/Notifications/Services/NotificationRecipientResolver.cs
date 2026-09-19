using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Features.Departments.Interfaces;
using MicroERP.Application.Features.Employees.Interfaces;
using MicroERP.Application.Features.Notifications.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.Notifications.Services;

public class NotificationRecipientResolver : INotificationRecipientResolver
{
    private readonly IApplicationDbContext _context;
    private readonly IEmployeeQueries _employeeQueries;
    private readonly IDepartmentQueries _departmentQueries;

    public NotificationRecipientResolver(
        IApplicationDbContext context,
        IEmployeeQueries employeeQueries,
        IDepartmentQueries departmentQueries)
    {
        _context = context;
        _employeeQueries = employeeQueries;
        _departmentQueries = departmentQueries;
    }

    public async Task<string?> ResolveAdministrativeRecipientAsync(
        int affectedEmployeeId,
        int departmentId,
        CancellationToken cancellationToken = default)
    {
        // =========================================================
        // 1. Try Department Manager
        // =========================================================

        var department =
            await _departmentQueries.GetByIdAsync(
                departmentId);

        if (department is not null &&
            department.ManagerEmployeeId.HasValue &&
            department.ManagerEmployeeId
                .Value != affectedEmployeeId)
        {
            var manager =
                await _employeeQueries.GetByIdAsync(
                    department.ManagerEmployeeId.Value);

            if (manager is not null)
            {
                return manager.UserId;
            }
        }

        // =========================================================
        // 2. Fallback: HR Department manager
        // =========================================================

        var hrCandidate =
            await _context.Departments
                .AsNoTracking()
                .Where(x =>
                    x.IsActive &&
                    !x.IsDeleted &&
                    (x.NameEn.Contains("HR") ||
                     x.NameEn.Contains("Human Resources") ||
                     x.NameEn.Contains("Human Resource") ||
                     x.NameAr.Contains("الموارد البشرية")))
                .Select(x => new
                {
                    x.Id,
                    x.ManagerEmployeeId,
                    EmployeeCount =
                        x.Employees.Count(
                            e => !e.IsDeleted)
                })
                .OrderByDescending(x =>
                    x.ManagerEmployeeId.HasValue)
                .ThenByDescending(x =>
                    x.EmployeeCount)
                .ThenByDescending(x =>
                    x.Id)
                .FirstOrDefaultAsync(
                    cancellationToken);

        if (hrCandidate is null ||
            !hrCandidate.ManagerEmployeeId.HasValue)
        {
            return null;
        }

        if (hrCandidate.ManagerEmployeeId.Value ==
            affectedEmployeeId)
        {
            return null;
        }

        var hrManager =
            await _employeeQueries.GetByIdAsync(
                hrCandidate.ManagerEmployeeId.Value);

        if (hrManager is null)
        {
            return null;
        }

        return hrManager.UserId;
    }
}
