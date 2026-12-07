using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.Interfaces;
using MicroERP.Domin.Entities.EmployeeAttendance;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.Services;

public class AttendanceAbsentService: IAttendanceAbsentService
{
    private readonly IApplicationDbContext _context;


    public AttendanceAbsentService(
        IApplicationDbContext context)
    {
        _context = context;
    }



    public async Task CreateAbsentRecordsAsync(
        DateOnly date,
        CancellationToken cancellationToken = default)
    {
        var employeeIds =
            await GetEligibleEmployeeIdsAsync(
                date,
                null,
                cancellationToken);

        if (!employeeIds.Any())
            return;

        await CreateAbsentRecordsCoreAsync(
            employeeIds,
            date,
            cancellationToken);
    }



    public async Task CreateAbsentRecordsForScopeAsync(
        DateOnly date,
        IReadOnlyCollection<int> employeeIds,
        CancellationToken cancellationToken = default)
    {
        if (employeeIds is null || employeeIds.Count == 0)
            return;

        var eligibleEmployeeIds =
            await GetEligibleEmployeeIdsAsync(
                date,
                employeeIds,
                cancellationToken);

        if (!eligibleEmployeeIds.Any())
            return;

        await CreateAbsentRecordsCoreAsync(
            eligibleEmployeeIds,
            date,
            cancellationToken);
    }



    private async Task<List<int>> GetEligibleEmployeeIdsAsync(
        DateOnly date,
        IReadOnlyCollection<int>? scope,
        CancellationToken cancellationToken)
    {
        var employeesQuery =
            _context.Employees
            .Where(x =>
                x.IsActive &&
                x.WorkScheduleId != null &&
                DateOnly.FromDateTime(x.HireDate) <= date);

        if (scope is not null)
        {
            employeesQuery =
                employeesQuery
                .Where(x => scope.Contains(x.Id));
        }

        var employees =
            await employeesQuery
            .Select(x => new
            {
                x.Id
            })
            .ToListAsync(cancellationToken);

        return employees
            .Select(x => x.Id)
            .ToList();
    }



    private async Task CreateAbsentRecordsCoreAsync(
        List<int> employeeIds,
        DateOnly date,
        CancellationToken cancellationToken)
    {



        // الموظفون الذين لديهم سجل حضور
        var existingRecords =
            await _context.AttendanceRecords
            .Where(x =>
                x.Date == date &&
                employeeIds.Contains(x.EmployeeId))
            .Select(x => x.EmployeeId)
            .ToListAsync(cancellationToken);



        // ==========================
        // Holiday
        // ==========================

        var isHoliday =
            await _context.Holidays
            .AnyAsync(
                x =>
                x.StartDate <= date &&
                x.EndDate >= date,
                cancellationToken);



        if (isHoliday)
        {
            await CreateSpecialRecordsAsync(
                employeeIds
                    .Except(existingRecords)
                    .ToList(),
                date,
                AttendanceStatus.Holiday,
                cancellationToken);

            return;
        }


        // ==========================
        // Weekend
        // ==========================

        if (date.DayOfWeek ==
            DayOfWeek.Friday)
        {
            await CreateSpecialRecordsAsync(
                employeeIds
                    .Except(existingRecords)
                    .ToList(),
                date,
                AttendanceStatus.Weekend,
                cancellationToken);

            return;
        }

        // ==========================
        // Leave
        // ==========================

        var employeesOnLeave =
            await _context.EmployeeLeaves
            .Where(x =>
                x.Status == LeaveStatus.Approved &&
                x.StartDate <= date &&
                x.EndDate >= date &&
                employeeIds.Contains(x.EmployeeId))
            .Select(x => x.EmployeeId)
            .ToListAsync(cancellationToken);



        // ==========================
        // Special Leave
        // ==========================

        var employeesOnSpecialLeave =
            await _context.EmployeeSpecialLeaves
            .Where(x =>
                x.Status == SpecialLeaveStatus.Approved &&
                x.StartDate <= date &&
                x.EndDate >= date &&
                employeeIds.Contains(x.EmployeeId))
            .Select(x => x.EmployeeId)
            .ToListAsync(cancellationToken);



        // دمج الإجازات العادية والخاصة
        var employeesInLeave =
            employeesOnLeave
                .Union(employeesOnSpecialLeave)
                .Distinct()
                .ToList();



        if (employeesInLeave.Any())
        {
            await CreateSpecialRecordsAsync(
                employeesInLeave
                    .Except(existingRecords)
                    .ToList(),
                date,
                AttendanceStatus.OnLeave,
                cancellationToken);
        }



        // إزالة موظفي الإجازة
        var remainingEmployees =
            employeeIds
                .Except(existingRecords)
                .Except(employeesInLeave)
                .ToList();



        if (!remainingEmployees.Any())
            return;



      



        // ==========================
        // Absent
        // ==========================

        await CreateSpecialRecordsAsync(
            remainingEmployees,
            date,
            AttendanceStatus.Absent,
            cancellationToken);
    }





    private async Task CreateSpecialRecordsAsync(
        List<int> employeeIds,
        DateOnly date,
        AttendanceStatus status,
        CancellationToken cancellationToken)
    {
        if (!employeeIds.Any())
            return;



        var records =
            employeeIds
            .Select(employeeId =>
                new AttendanceRecord
                {
                    EmployeeId = employeeId,

                    Date = date,

                    ExpectedMinutes = 0,

                    LostTimeMinutes = 0,

                    LateMinutes = 0,

                    EarlyLeaveMinutes = 0,

                    Status = status
                })
            .ToList();



        await _context.AttendanceRecords
            .AddRangeAsync(
                records,
                cancellationToken);



        await _context.SaveChangesAsync(
            cancellationToken);
    }
}