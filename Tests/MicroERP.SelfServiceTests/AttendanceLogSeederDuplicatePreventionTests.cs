using MicroERP.Application;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Features.EmployeeAttendance.AttendanceLogs.Services;
using MicroERP.Domin.Entities.EmployeeAttendance;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Entities.Payrolls;
using MicroERP.Domin.Entities.Policies;
using MicroERP.Domin.Identity;
using MicroERP.Persistence;
using MicroERP.Persistence.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MicroERP.SelfServiceTests;

// Narrow duplicate-prevention facts for the two seeder branches that
// historically created logs without the HasAttendanceLogsAsync guard used
// by the fall-through path: the Friday-selected branch and the official
// holiday branch. Each focused test plants already-existing, already
// processed logs with NO attendance record for the date (so the earlier
// record-existence skip cannot mask a missing guard) and asserts the
// seeder adds nothing. A full run-twice test then checks end-to-end
// idempotence. InMemory is sufficient: no unique index is being proved
// here, only branch guard behaviour.
public sealed class AttendanceLogSeederDuplicatePreventionTests
{
    private const int SeederDeviceId = 2;

    private const string EmployeeOneMapping = "5001";

    private static readonly DateOnly FirstFriday = new(2026, 10, 2);

    private static readonly DateOnly HolidayDate = new(2026, 10, 5);

    private readonly string _dbName =
        $"selfservice-seederdup-{Guid.NewGuid()}";

    // ---------------------------------------------------------------
    // Fixtures: device Id 2 (the seeder's guard), one employee whose Id
    // is 1 (GetFridayNumber(2026-10-02) == 1, so 2026-10-02 is a
    // Friday-selected date for this employee), the default overtime
    // policy the weekend/holiday processing path requires, and a one-day
    // official holiday inside the seeder window.
    // ---------------------------------------------------------------

    private void CreateFixtures()
    {
        using var context = CreateContext();

        var schedule = new WorkSchedule
        {
            Name = "DupTwoShift",
            FirstShiftStart = new TimeOnly(8, 0),
            FirstShiftEnd = new TimeOnly(12, 0),
            SecondShiftStart = new TimeOnly(14, 0),
            SecondShiftEnd = new TimeOnly(16, 30),
            LateGraceMinutes = 0,
            EarlyLeaveGraceMinutes = 0,
            MinimumWorkMinutes = 480,
        };
        context.WorkSchedules.Add(schedule);

        context.AttendanceDevices.Add(new AttendanceDevice
        {
            Id = SeederDeviceId,
            Name = "Dup Device",
            DeviceCode = "DUP-2",
            IsActiveDevice = true,
        });

        context.OvertimePolicies.Add(new OvertimePolicy
        {
            Name = "Dup Default",
            IsDefault = true,
            NormalMultiplier = 1.0m,
            WeekendMultiplier = 1.5m,
            HolidayMultiplier = 1.5m,
            MinimumWeekendHolidayWorkMinutes = 60,
            WorkingHoursPerDay = 8,
            MaxHoursPerDay = 4,
        });

        context.PayrollPolicys.Add(new PayrollPolicy
        {
            Name = "Dup Default",
            IsDefault = true,
            WorkingDays = 22,
            WorkingMinutesPerDay = 480,
            MonthlyFreeMinutes = 0,
        });

        context.SalaryComponents.Add(new SalaryComponent
        {
            NameAr = "الراتب الأساسي",
            NameEn = "Basic Salary",
            Code = "BASIC",
        });

        context.Holidays.Add(new Holiday
        {
            Name = "Dup Holiday",
            StartDate = HolidayDate,
            EndDate = HolidayDate,
        });

        context.SaveChanges();

        var userId = "dup-seed-1";
        var employee = new Employee
        {
            Phone = "0500000001",
            Salary = 10000m,
            HireDate = new DateTime(2024, 1, 1),
            UserId = userId,
            User = new ApplicationUser
            {
                Id = userId,
                UserName = userId,
                FullName = userId,
            },
            Department = new Department
            {
                Code = "DUP",
                NameAr = "Dup",
                NameEn = "Dup",
            },
            WorkSchedule = schedule,
        };
        context.Employees.Add(employee);
        context.SaveChanges();

        // First employee row → Id 1.
        Assert.Equal(1, employee.Id);

        var basicComponent = context.SalaryComponents
            .Single(x => x.Code == "BASIC");

        context.EmployeeSalaryComponents.Add(
            new EmployeeSalaryComponent
            {
                EmployeeId = employee.Id,
                SalaryComponentId = basicComponent.Id,
                EffectiveFrom = new DateOnly(2024, 1, 1),
                Amount = 10000m,
                IsActiveComponent = true,
            });

        context.EmployeeAttendanceDevices.Add(
            new EmployeeAttendanceDevice
            {
                EmployeeId = employee.Id,
                AttendanceDeviceId = SeederDeviceId,
                DeviceEmployeeId = EmployeeOneMapping,
            });
        context.SaveChanges();
    }

    private void PlantProcessedLogs(
        DateOnly date,
        int count,
        string deviceEmployeeId = EmployeeOneMapping)
    {
        using var context = CreateContext();

        for (var i = 0; i < count; i++)
        {
            context.AttendanceLogs.Add(new AttendanceLog
            {
                AttendanceDeviceId = SeederDeviceId,
                DeviceEmployeeId = deviceEmployeeId,
                LogTime = date
                    .ToDateTime(TimeOnly.MinValue)
                    .AddHours(7 + i),
                IsProcessed = true,
            });
        }

        context.SaveChanges();
    }

    private int LogCount(DateOnly? date = null)
    {
        using var context = CreateContext();

        var query = context.AttendanceLogs.AsQueryable();

        if (date is not null)
        {
            var dayStart = date.Value.ToDateTime(TimeOnly.MinValue);
            query = query.Where(x =>
                x.LogTime >= dayStart &&
                x.LogTime < dayStart.AddDays(1));
        }

        return query.Count();
    }

    private int FridaySelectedLogCount() =>
        LogCountForMapping(FirstFriday, EmployeeOneMapping);

    private int LogCountForMapping(
        DateOnly date,
        string deviceEmployeeId)
    {
        using var context = CreateContext();

        var dayStart = date.ToDateTime(TimeOnly.MinValue);

        return context.AttendanceLogs.Count(x =>
            x.DeviceEmployeeId == deviceEmployeeId &&
            x.LogTime >= dayStart &&
            x.LogTime < dayStart.AddDays(1));
    }

    private ApplicationDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(_dbName)
            .Options);

    private ServiceProvider BuildProvider()
    {
        var services = new ServiceCollection();
        services.AddOptions();
        services.AddApplication();
        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseInMemoryDatabase(_dbName));
        services.AddScoped<IApplicationDbContext>(sp =>
            sp.GetRequiredService<ApplicationDbContext>());
        services.AddSingleton<IAttendanceOperationCoordinator>(
            new AttendanceOperationCoordinator());

        return services.BuildServiceProvider();
    }

    private static async Task RunSeederAsync(ServiceProvider provider)
    {
        // Fresh scope per run: mirrors production, where the seeder's
        // scope disposal would discard anything it did not save.
        using var scope = provider
            .GetRequiredService<IServiceScopeFactory>()
            .CreateScope();

        var context =
            scope.ServiceProvider
                .GetRequiredService<IApplicationDbContext>();

        await AttendanceLogSeeder.SeedAsync(
            context,
            scope.ServiceProvider);
    }

    // ---------------------------------------------------------------
    // Friday-selected branch guard.
    // ---------------------------------------------------------------

    [Fact]
    public async Task FridayBranch_WhenLogsAlreadyExist_CreatesNoDuplicates()
    {
        CreateFixtures();

        const int planted = 2;
        PlantProcessedLogs(FirstFriday, planted);
        Assert.Equal(planted, FridaySelectedLogCount());

        await using var provider = BuildProvider();
        await RunSeederAsync(provider);

        // Without the HasAttendanceLogsAsync guard in the Friday-selected
        // branch the seeder would append a fresh pattern for this date.
        Assert.Equal(planted, FridaySelectedLogCount());
    }

    // ---------------------------------------------------------------
    // Official holiday branch guard.
    // ---------------------------------------------------------------

    [Fact]
    public async Task HolidayBranch_WhenLogsAlreadyExist_CreatesNoDuplicates()
    {
        CreateFixtures();

        const int planted = 3;
        PlantProcessedLogs(HolidayDate, planted);
        Assert.Equal(planted, LogCount(HolidayDate));

        await using var provider = BuildProvider();
        await RunSeederAsync(provider);

        // Without the guard the holiday branch would re-create logs even
        // though the fall-through path has checked for years.
        Assert.Equal(planted, LogCount(HolidayDate));
    }

    // ---------------------------------------------------------------
    // End-to-end idempotence: a second full run adds nothing.
    // ---------------------------------------------------------------

    [Fact]
    public async Task SeedTwice_SecondRunAddsNoLogs()
    {
        CreateFixtures();

        await using var provider = BuildProvider();

        await RunSeederAsync(provider);
        var afterFirst = LogCount();

        await RunSeederAsync(provider);
        var afterSecond = LogCount();

        Assert.True(
            afterFirst > 0,
            "The first seeder run must produce logs.");
        Assert.Equal(afterFirst, afterSecond);
    }
}
