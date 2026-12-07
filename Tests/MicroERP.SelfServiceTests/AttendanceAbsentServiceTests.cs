using MicroERP.Application.Features.EmployeeAttendance.Attendance.Services;
using MicroERP.Domin.Entities.EmployeeAttendance;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;
using MicroERP.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MicroERP.SelfServiceTests;

public sealed class AttendanceAbsentServiceTests : IDisposable
{
    // Friday: 2026-10-23. Guarded by a DayOfWeek assertion in each test
    // so a calendar mistake can never silently weaken coverage.
    private static readonly DateOnly Friday = new(2026, 10, 23);

    private readonly ApplicationDbContext _context;
    private readonly AttendanceAbsentService _service;

    public AttendanceAbsentServiceTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"selfservice-absent-{Guid.NewGuid()}")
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
        string userId)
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
            HireDate = new DateTime(2024, 1, 1),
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
    public async Task Friday_WithExistingRecord_DoesNotCreateDuplicate()
    {
        Assert.Equal(DayOfWeek.Friday, Friday.DayOfWeek);

        var schedule = AddSchedule();
        var withRecord = AddScheduledEmployee(schedule, "emp-with-record");
        var withoutRecord =
            AddScheduledEmployee(schedule, "emp-without-record");

        _context.AttendanceRecords.Add(new AttendanceRecord
        {
            EmployeeId = withRecord.Id,
            Date = Friday,
            Status = AttendanceStatus.Weekend,
        });
        _context.SaveChanges();

        await _service.CreateAbsentRecordsAsync(Friday);

        var records = _context.AttendanceRecords.ToList();

        Assert.Equal(2, records.Count);
        Assert.Single(
            records,
            x => x.EmployeeId == withRecord.Id && x.Date == Friday);
        Assert.Single(
            records,
            x =>
                x.EmployeeId == withoutRecord.Id &&
                x.Date == Friday &&
                x.Status == AttendanceStatus.Weekend);
    }

    [Fact]
    public async Task Friday_RepeatedRuns_DoNotCreateDuplicates()
    {
        Assert.Equal(DayOfWeek.Friday, Friday.DayOfWeek);

        var schedule = AddSchedule();
        AddScheduledEmployee(schedule, "emp-a");
        AddScheduledEmployee(schedule, "emp-b");

        await _service.CreateAbsentRecordsAsync(Friday);
        await _service.CreateAbsentRecordsAsync(Friday);

        var fridayRecords = _context.AttendanceRecords
            .Where(x => x.Date == Friday)
            .ToList();

        Assert.Equal(2, fridayRecords.Count);
        Assert.All(
            fridayRecords,
            x => Assert.Equal(AttendanceStatus.Weekend, x.Status));
    }

    [Fact]
    public async Task Weekday_WithoutRecord_CreatesAbsentUnchanged()
    {
        var monday = new DateOnly(2026, 10, 26);
        Assert.Equal(DayOfWeek.Monday, monday.DayOfWeek);

        var schedule = AddSchedule();
        var employee = AddScheduledEmployee(schedule, "emp-monday");

        await _service.CreateAbsentRecordsAsync(monday);

        var record = Assert.Single(
            _context.AttendanceRecords.Where(x => x.Date == monday));

        Assert.Equal(employee.Id, record.EmployeeId);
        Assert.Equal(AttendanceStatus.Absent, record.Status);
    }
}
