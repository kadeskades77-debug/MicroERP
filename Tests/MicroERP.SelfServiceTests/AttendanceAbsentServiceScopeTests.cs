using MicroERP.Application.Features.EmployeeAttendance.Attendance.Services;
using MicroERP.Domin.Entities.EmployeeAttendance;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;
using MicroERP.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MicroERP.SelfServiceTests;

/// <summary>
/// P2 core-service corrections (plan §18-4, §18-16, §18-18): scope isolation
/// of CreateAbsentRecordsForScopeAsync, the hire-date guard on the shared
/// employee query, legacy-method behaviour preservation, and pre-check-based
/// idempotency. No database, pipeline, or unique-index race is exercised —
/// the EF InMemory provider enforces no relational unique indexes, so genuine
/// concurrent-insert verification is deferred to relational-provider tests
/// (plan §18 caution; P4/P5).
/// </summary>
public sealed class AttendanceAbsentServiceScopeTests : IDisposable
{
    // Monday: 2026-11-02. Guarded by a DayOfWeek assertion in each test
    // so a calendar mistake can never silently weaken coverage.
    private static readonly DateOnly Weekday = new(2026, 11, 2);

    // After Weekday — used for the pre-hire-date exclusion cases.
    private static readonly DateTime AfterWeekday = new(2026, 11, 10);

    private readonly ApplicationDbContext _context;
    private readonly AttendanceAbsentService _service;

    public AttendanceAbsentServiceScopeTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"selfservice-absent-scope-{Guid.NewGuid()}")
            .Options;

        _context = new ApplicationDbContext(options);
        _service = new AttendanceAbsentService(_context);
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private WorkSchedule AddSchedule()
    {
        var schedule = new WorkSchedule
        {
            Name = "Standard",
            FirstShiftStart = new TimeOnly(8, 0),
            FirstShiftEnd = new TimeOnly(16, 0),
            MinimumWorkMinutes = 480,
        };

        _context.WorkSchedules.Add(schedule);
        _context.SaveChanges();

        return schedule;
    }

    private Employee AddScheduledEmployee(
        WorkSchedule schedule,
        string userId,
        DateTime? hireDate = null)
    {
        var department = new Department
        {
            Code = "ENG",
            NameAr = "Engineering",
            NameEn = "Engineering",
        };

        var user = new ApplicationUser
        {
            Id = userId,
            UserName = userId,
            FullName = userId,
        };

        var employee = new Employee
        {
            Phone = "0500000000",
            Salary = 10000m,
            HireDate = hireDate ?? new DateTime(2024, 1, 1),
            UserId = userId,
            User = user,
            Department = department,
            WorkSchedule = schedule,
        };

        _context.Employees.Add(employee);
        _context.SaveChanges();

        return employee;
    }

    [Fact]
    public async Task TargetedScope_OutOfScopeEmployees_AreUntouched()
    {
        Assert.Equal(DayOfWeek.Monday, Weekday.DayOfWeek);

        var schedule = AddSchedule();
        var inScopeA = AddScheduledEmployee(schedule, "scope-a");
        var inScopeB = AddScheduledEmployee(schedule, "scope-b");
        var outOfScope = AddScheduledEmployee(schedule, "scope-c");

        await _service.CreateAbsentRecordsForScopeAsync(
            Weekday,
            new[] { inScopeA.Id, inScopeB.Id });

        var records = _context.AttendanceRecords.ToList();

        Assert.Equal(2, records.Count);
        Assert.Single(
            records,
            x =>
                x.EmployeeId == inScopeA.Id &&
                x.Date == Weekday &&
                x.Status == AttendanceStatus.Absent);
        Assert.Single(
            records,
            x =>
                x.EmployeeId == inScopeB.Id &&
                x.Date == Weekday &&
                x.Status == AttendanceStatus.Absent);
        Assert.DoesNotContain(records, x => x.EmployeeId == outOfScope.Id);
    }

    [Fact]
    public async Task TargetedScope_EmptyScope_CreatesNoRecords()
    {
        Assert.Equal(DayOfWeek.Monday, Weekday.DayOfWeek);

        var schedule = AddSchedule();
        AddScheduledEmployee(schedule, "scope-empty");

        await _service.CreateAbsentRecordsForScopeAsync(
            Weekday,
            Array.Empty<int>());

        Assert.Empty(_context.AttendanceRecords.ToList());
    }

    [Fact]
    public async Task TargetedScope_NullScope_DoesNotFallBackToAllEmployees()
    {
        Assert.Equal(DayOfWeek.Monday, Weekday.DayOfWeek);

        var schedule = AddSchedule();
        AddScheduledEmployee(schedule, "scope-null");

        await _service.CreateAbsentRecordsForScopeAsync(
            Weekday,
            null!);

        Assert.Empty(_context.AttendanceRecords.ToList());
    }

    [Fact]
    public async Task TargetedScope_HireDateAfterDate_IsExcluded()
    {
        Assert.Equal(DayOfWeek.Monday, Weekday.DayOfWeek);

        var schedule = AddSchedule();
        var notYetHired =
            AddScheduledEmployee(schedule, "scope-late", AfterWeekday);

        await _service.CreateAbsentRecordsForScopeAsync(
            Weekday,
            new[] { notYetHired.Id });

        Assert.Empty(_context.AttendanceRecords.ToList());
    }

    [Fact]
    public async Task TargetedScope_HireDateEqualsDate_IsEligible()
    {
        Assert.Equal(DayOfWeek.Monday, Weekday.DayOfWeek);

        var schedule = AddSchedule();
        var hiredThatDay =
            AddScheduledEmployee(
                schedule,
                "scope-sameday",
                new DateTime(2026, 11, 2));

        await _service.CreateAbsentRecordsForScopeAsync(
            Weekday,
            new[] { hiredThatDay.Id });

        var record = Assert.Single(
            _context.AttendanceRecords
                .Where(x => x.Date == Weekday)
                .ToList());

        Assert.Equal(hiredThatDay.Id, record.EmployeeId);
        Assert.Equal(AttendanceStatus.Absent, record.Status);
    }

    [Fact]
    public async Task LegacyScope_HireDateAfterDate_IsExcluded()
    {
        Assert.Equal(DayOfWeek.Monday, Weekday.DayOfWeek);

        var schedule = AddSchedule();
        var notYetHired =
            AddScheduledEmployee(schedule, "legacy-late", AfterWeekday);
        var established =
            AddScheduledEmployee(schedule, "legacy-established");

        await _service.CreateAbsentRecordsAsync(Weekday);

        var records = _context.AttendanceRecords.ToList();

        Assert.Single(
            records,
            x =>
                x.EmployeeId == established.Id &&
                x.Date == Weekday &&
                x.Status == AttendanceStatus.Absent);
        Assert.DoesNotContain(records, x => x.EmployeeId == notYetHired.Id);
    }

    [Fact]
    public async Task LegacyScope_ProcessesAllEligibleEmployees()
    {
        Assert.Equal(DayOfWeek.Monday, Weekday.DayOfWeek);

        var schedule = AddSchedule();
        var employeeA = AddScheduledEmployee(schedule, "legacy-all-a");
        var employeeB = AddScheduledEmployee(schedule, "legacy-all-b");

        await _service.CreateAbsentRecordsAsync(Weekday);

        var records = _context.AttendanceRecords.ToList();

        Assert.Equal(2, records.Count);
        Assert.Single(
            records,
            x =>
                x.EmployeeId == employeeA.Id &&
                x.Date == Weekday &&
                x.Status == AttendanceStatus.Absent);
        Assert.Single(
            records,
            x =>
                x.EmployeeId == employeeB.Id &&
                x.Date == Weekday &&
                x.Status == AttendanceStatus.Absent);
    }

    [Fact]
    public async Task TargetedScope_ExistingRecord_IsNotOverwritten()
    {
        Assert.Equal(DayOfWeek.Monday, Weekday.DayOfWeek);

        var schedule = AddSchedule();
        var employee = AddScheduledEmployee(schedule, "scope-existing");

        _context.AttendanceRecords.Add(new AttendanceRecord
        {
            EmployeeId = employee.Id,
            Date = Weekday,
            Status = AttendanceStatus.Present,
        });
        _context.SaveChanges();

        await _service.CreateAbsentRecordsForScopeAsync(
            Weekday,
            new[] { employee.Id });

        var record = Assert.Single(
            _context.AttendanceRecords
                .Where(x => x.Date == Weekday)
                .ToList());

        Assert.Equal(employee.Id, record.EmployeeId);
        Assert.Equal(AttendanceStatus.Present, record.Status);
    }

    [Fact]
    public async Task TargetedScope_Rerun_DoesNotCreateDuplicates()
    {
        Assert.Equal(DayOfWeek.Monday, Weekday.DayOfWeek);

        var schedule = AddSchedule();
        var employeeA = AddScheduledEmployee(schedule, "scope-rerun-a");
        var employeeB = AddScheduledEmployee(schedule, "scope-rerun-b");
        var scope = new[] { employeeA.Id, employeeB.Id };

        await _service.CreateAbsentRecordsForScopeAsync(Weekday, scope);
        await _service.CreateAbsentRecordsForScopeAsync(Weekday, scope);

        var records = _context.AttendanceRecords.ToList();

        Assert.Equal(2, records.Count);
        Assert.All(
            records,
            x => Assert.Equal(AttendanceStatus.Absent, x.Status));
    }

    [Fact]
    public async Task LegacyScope_Rerun_DoesNotCreateDuplicates()
    {
        Assert.Equal(DayOfWeek.Monday, Weekday.DayOfWeek);

        var schedule = AddSchedule();
        AddScheduledEmployee(schedule, "legacy-rerun-a");
        AddScheduledEmployee(schedule, "legacy-rerun-b");

        await _service.CreateAbsentRecordsAsync(Weekday);
        await _service.CreateAbsentRecordsAsync(Weekday);

        var records = _context.AttendanceRecords.ToList();

        Assert.Equal(2, records.Count);
        Assert.All(
            records,
            x => Assert.Equal(AttendanceStatus.Absent, x.Status));
    }
}
