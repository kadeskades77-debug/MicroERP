using MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs.Overtime;
using MicroERP.Domin.Entities.EmployeeAttendance;

namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.Helper;

/// <summary>
/// Single source of truth for the overtime report/list filters. The report
/// query and approval-snapshot creation both apply this helper so the list
/// and Select All can never drift.
/// </summary>
public static class OvertimeQueryFilters
{
    public static IQueryable<EmployeeOvertime> Apply(
        IQueryable<EmployeeOvertime> query,
        OvertimeReportFilterDto? filter)
    {
        if (filter == null)
        {
            return query;
        }

        if (filter.EmployeeId.HasValue)
        {
            query = query.Where(x =>
                x.EmployeeId == filter.EmployeeId.Value);
        }

        if (filter.DepartmentId.HasValue)
        {
            query = query.Where(x =>
                x.Employee.DepartmentId ==
                filter.DepartmentId.Value);
        }

        if (filter.FromDate.HasValue)
        {
            var fromDate = filter.FromDate.Value.Date;

            query = query.Where(x =>
                x.StartDateTime >= fromDate);
        }

        if (filter.ToDate.HasValue)
        {
            var toDateExclusive =
                filter.ToDate.Value.Date.AddDays(1);
            query = query.Where(x =>
                x.StartDateTime < toDateExclusive);
        }

        if (filter.Type.HasValue)
        {
            query = query.Where(x =>
                x.Type == filter.Type.Value);
        }

        if (filter.Status.HasValue)
        {
            query = query.Where(x =>
                x.Status == filter.Status.Value);
        }

        if (filter.Source.HasValue)
        {
            query = query.Where(x =>
                x.Source == filter.Source.Value);
        }

        if (filter.IsPaid.HasValue)
        {
            query = query.Where(x =>
                x.IsPaid == filter.IsPaid.Value);
        }

        return query;
    }
}
