using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Employees.Reports.DTOs;
using MicroERP.Application.Features.Employees.Reports.Interfaces;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.Employees.Reports.Queries;

public class EmployeeReportQueries : IEmployeeReportQueries
{
    private readonly IApplicationDbContext _context;

    public EmployeeReportQueries(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<Result<EmployeeReportsSummaryDto>> GetSummaryAsync(
        CancellationToken cancellationToken = default)
    {
        var employees = _context.Employees.AsNoTracking();

        var totalEmployees = await employees.CountAsync(cancellationToken);

        var activeEmployees = await employees.CountAsync(
            x => x.Status == EmployeeStatus.Active,
            cancellationToken);

        var byDepartment = await employees
            .GroupBy(x => new { x.DepartmentId, x.Department.NameEn, x.Department.NameAr })
            .Select(g => new EmployeeByDepartmentDto
            {
                DepartmentId = g.Key.DepartmentId,
                DepartmentName = g.Key.NameEn,
                DepartmentNameAr = g.Key.NameAr,
                EmployeeCount = g.Count(),
            })
            .OrderBy(x => x.DepartmentId)
            .ToListAsync(cancellationToken);

        var summary = new EmployeeReportsSummaryDto
        {
            TotalEmployees = totalEmployees,
            ActiveEmployees = activeEmployees,
            InactiveEmployees = totalEmployees - activeEmployees,
            ByDepartment = byDepartment,
        };

        return Result<EmployeeReportsSummaryDto>.Succeeded(summary);
    }
}
