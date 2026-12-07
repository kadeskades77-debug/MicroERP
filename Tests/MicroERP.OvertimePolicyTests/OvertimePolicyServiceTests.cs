using MicroERP.Application.Features.EmployeeAttendance.Attendance.OvertimePolicies.DTOs;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.OvertimePolicies.Services;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.OvertimePolicies.Validators;
using MicroERP.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MicroERP.OvertimePolicyTests;

public sealed class OvertimePolicyServiceTests : IDisposable
{
    private readonly ApplicationDbContext _context;
    private readonly OvertimePolicyService _service;

    public OvertimePolicyServiceTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"overtime-policy-{Guid.NewGuid()}")
            .Options;

        _context = new ApplicationDbContext(options);

        _service = new OvertimePolicyService(
            _context,
            new CreateOvertimePolicyDtoValidator(),
            new UpdateOvertimePolicyDtoValidator());

        var seeded = _context.OvertimePolicies.ToList();

        _context.OvertimePolicies.RemoveRange(seeded);

        _context.SaveChanges();
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static CreateOvertimePolicyDto NewCreateDto(
        string name = "Overtime Policy",
        decimal normalMultiplier = 1.25m,
        decimal weekendMultiplier = 1.50m,
        decimal holidayMultiplier = 2.00m,
        int minimumWeekendHolidayWorkMinutes = 60,
        int workingHoursPerDay = 8,
        int maxHoursPerDay = 4,
        int minimumNormalOvertimeMinutes = 0,
        bool requireApproval = true,
        bool isDefault = false)
    {
        return new CreateOvertimePolicyDto
        {
            Name = name,

            NormalMultiplier = normalMultiplier,

            WeekendMultiplier = weekendMultiplier,

            HolidayMultiplier = holidayMultiplier,

            MinimumWeekendHolidayWorkMinutes =
                minimumWeekendHolidayWorkMinutes,

            WorkingHoursPerDay = workingHoursPerDay,

            MaxHoursPerDay = maxHoursPerDay,

            MinimumNormalOvertimeMinutes =
                minimumNormalOvertimeMinutes,

            RequireApproval = requireApproval,

            IsDefault = isDefault
        };
    }

    [Fact]
    public async Task Create_HappyPath_PersistsAllFields()
    {
        var result = await _service.CreateAsync(
            NewCreateDto());

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);

        var data = result.Data!;

        Assert.True(data.Id > 0);
        Assert.Equal("Overtime Policy", data.Name);
        Assert.Equal(1.25m, data.NormalMultiplier);
        Assert.Equal(1.50m, data.WeekendMultiplier);
        Assert.Equal(2.00m, data.HolidayMultiplier);
        Assert.Equal(60, data.MinimumWeekendHolidayWorkMinutes);
        Assert.Equal(8, data.WorkingHoursPerDay);
        Assert.Equal(4, data.MaxHoursPerDay);
        Assert.Equal(0, data.MinimumNormalOvertimeMinutes);
        Assert.True(data.RequireApproval);
        Assert.False(data.IsDefault);
        Assert.True(data.IsActive);

        var stored = _context.OvertimePolicies
            .AsNoTracking()
            .Single(x => x.Id == data.Id);

        Assert.Equal("Overtime Policy", stored.Name);
        Assert.Equal(1.25m, stored.NormalMultiplier);
        Assert.Equal(1.50m, stored.WeekendMultiplier);
        Assert.Equal(2.00m, stored.HolidayMultiplier);
        Assert.Equal(60, stored.MinimumWeekendHolidayWorkMinutes);
        Assert.Equal(8, stored.WorkingHoursPerDay);
        Assert.Equal(4, stored.MaxHoursPerDay);
        Assert.Equal(0, stored.MinimumNormalOvertimeMinutes);
        Assert.True(stored.RequireApproval);
        Assert.False(stored.IsDefault);
        Assert.True(stored.IsActive);
    }

    [Fact]
    public async Task GetById_And_GetAll_ReturnCreatedPolicy()
    {
        var created = await _service.CreateAsync(
            NewCreateDto(name: "Weekend Heavy"));

        Assert.True(created.Success, created.Message);
        Assert.NotNull(created.Data);

        var id = created.Data!.Id;

        var byId = await _service.GetByIdAsync(id);

        Assert.True(byId.Success, byId.Message);
        Assert.NotNull(byId.Data);
        Assert.Equal(id, byId.Data!.Id);
        Assert.Equal("Weekend Heavy", byId.Data.Name);

        var all = await _service.GetAllAsync();

        Assert.True(all.Success, all.Message);
        Assert.NotNull(all.Data);

        var item = Assert.Single(
            all.Data!,
            x => x.Id == id);

        Assert.Equal("Weekend Heavy", item.Name);
        Assert.True(item.IsActive);
    }

    [Fact]
    public async Task GetById_UnknownId_Fails()
    {
        var result = await _service.GetByIdAsync(999999);

        Assert.False(result.Success);
        Assert.Contains("not found", result.Message);
    }

    [Fact]
    public async Task Update_HappyPath_AppliesProvidedFields()
    {
        var created = await _service.CreateAsync(
            NewCreateDto());

        Assert.True(created.Success, created.Message);
        Assert.NotNull(created.Data);

        var id = created.Data!.Id;

        var result = await _service.UpdateAsync(
            id,
            new UpdateOvertimePolicyDto
            {
                Name = "Renamed Policy",
                NormalMultiplier = 1.50m,
                WeekendMultiplier = 2.00m,
                HolidayMultiplier = 2.50m,
                MinimumWeekendHolidayWorkMinutes = 90,
                WorkingHoursPerDay = 9,
                MaxHoursPerDay = 6,
                MinimumNormalOvertimeMinutes = 30,
                RequireApproval = false,
                IsActive = false
            });

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);

        var data = result.Data!;

        Assert.Equal("Renamed Policy", data.Name);
        Assert.Equal(1.50m, data.NormalMultiplier);
        Assert.Equal(2.00m, data.WeekendMultiplier);
        Assert.Equal(2.50m, data.HolidayMultiplier);
        Assert.Equal(90, data.MinimumWeekendHolidayWorkMinutes);
        Assert.Equal(9, data.WorkingHoursPerDay);
        Assert.Equal(6, data.MaxHoursPerDay);
        Assert.Equal(30, data.MinimumNormalOvertimeMinutes);
        Assert.False(data.RequireApproval);
        Assert.False(data.IsActive);

        var stored = _context.OvertimePolicies
            .AsNoTracking()
            .Single(x => x.Id == id);

        Assert.Equal("Renamed Policy", stored.Name);
        Assert.Equal(1.50m, stored.NormalMultiplier);
        Assert.Equal(6, stored.MaxHoursPerDay);
        Assert.False(stored.IsActive);
    }

    [Fact]
    public async Task Update_OmittedFields_KeepStoredValues()
    {
        var created = await _service.CreateAsync(
            NewCreateDto(name: "Stable"));

        Assert.True(created.Success, created.Message);
        Assert.NotNull(created.Data);

        var id = created.Data!.Id;

        var result = await _service.UpdateAsync(
            id,
            new UpdateOvertimePolicyDto
            {
                MaxHoursPerDay = 5
            });

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);

        Assert.Equal("Stable", result.Data!.Name);
        Assert.Equal(1.25m, result.Data.NormalMultiplier);
        Assert.Equal(8, result.Data.WorkingHoursPerDay);
        Assert.Equal(5, result.Data.MaxHoursPerDay);
        Assert.True(result.Data.IsActive);
    }

    [Fact]
    public async Task Update_UnknownId_Fails()
    {
        var result = await _service.UpdateAsync(
            999999,
            new UpdateOvertimePolicyDto
            {
                Name = "Nope"
            });

        Assert.False(result.Success);
        Assert.Contains("not found", result.Message);
    }

    [Fact]
    public async Task Delete_NonDefault_Succeeds()
    {
        var created = await _service.CreateAsync(
            NewCreateDto());

        Assert.True(created.Success, created.Message);
        Assert.NotNull(created.Data);

        var id = created.Data!.Id;

        var result = await _service.DeleteAsync(id);

        Assert.True(result.Success, result.Message);
        Assert.False(
            _context.OvertimePolicies
                .AsNoTracking()
                .Any(x => x.Id == id));
    }

    [Fact]
    public async Task Delete_UnknownId_Fails()
    {
        var result = await _service.DeleteAsync(999999);

        Assert.False(result.Success);
        Assert.Contains("not found", result.Message);
    }

    // =========================================================
    // Validation failures
    // =========================================================

    [Fact]
    public async Task Create_EmptyName_Fails()
    {
        var result = await _service.CreateAsync(
            NewCreateDto(name: string.Empty));

        Assert.False(result.Success);
        Assert.Contains("Name", result.Message);
        Assert.False(_context.OvertimePolicies.AsNoTracking().Any());
    }

    [Fact]
    public async Task Create_NameLongerThan200_Fails()
    {
        var result = await _service.CreateAsync(
            NewCreateDto(name: new string('x', 201)));

        Assert.False(result.Success);
        Assert.Contains("200 characters", result.Message);
        Assert.False(_context.OvertimePolicies.AsNoTracking().Any());
    }

    [Fact]
    public async Task Create_NegativeMultiplier_Fails()
    {
        var result = await _service.CreateAsync(
            NewCreateDto(normalMultiplier: -0.5m));

        Assert.False(result.Success);
        Assert.Contains("Normal multiplier", result.Message);
        Assert.False(_context.OvertimePolicies.AsNoTracking().Any());
    }

    [Fact]
    public async Task Create_MultiplierWithThreeDecimalPlaces_Fails()
    {
        var result = await _service.CreateAsync(
            NewCreateDto(weekendMultiplier: 1.505m));

        Assert.False(result.Success);
        Assert.Contains("decimal places", result.Message);
        Assert.False(_context.OvertimePolicies.AsNoTracking().Any());
    }

    [Fact]
    public async Task Create_ZeroWorkingHoursPerDay_Fails()
    {
        var result = await _service.CreateAsync(
            NewCreateDto(workingHoursPerDay: 0));

        Assert.False(result.Success);
        Assert.Contains("Working hours per day", result.Message);
        Assert.False(_context.OvertimePolicies.AsNoTracking().Any());
    }

    [Fact]
    public async Task Create_ZeroMaxHoursPerDay_Fails()
    {
        var result = await _service.CreateAsync(
            NewCreateDto(maxHoursPerDay: 0));

        Assert.False(result.Success);
        Assert.Contains("Max hours per day", result.Message);
        Assert.False(_context.OvertimePolicies.AsNoTracking().Any());
    }

    [Fact]
    public async Task Create_NegativeMinimumMinutes_Fails()
    {
        var result = await _service.CreateAsync(
            NewCreateDto(minimumNormalOvertimeMinutes: -1));

        Assert.False(result.Success);
        Assert.Contains(
            "Minimum normal overtime minutes",
            result.Message);
        Assert.False(_context.OvertimePolicies.AsNoTracking().Any());
    }

    [Fact]
    public async Task Create_NegativeMinimumWeekendHolidayMinutes_Fails()
    {
        var result = await _service.CreateAsync(
            NewCreateDto(minimumWeekendHolidayWorkMinutes: -5));

        Assert.False(result.Success);
        Assert.Contains(
            "Minimum weekend/holiday work minutes",
            result.Message);
        Assert.False(_context.OvertimePolicies.AsNoTracking().Any());
    }

    [Fact]
    public async Task Update_NegativeMultiplier_Fails_AndKeepsStoredValue()
    {
        var created = await _service.CreateAsync(
            NewCreateDto());

        Assert.True(created.Success, created.Message);
        Assert.NotNull(created.Data);

        var id = created.Data!.Id;

        var result = await _service.UpdateAsync(
            id,
            new UpdateOvertimePolicyDto
            {
                HolidayMultiplier = -1m
            });

        Assert.False(result.Success);
        Assert.Contains("Holiday multiplier", result.Message);

        var stored = _context.OvertimePolicies
            .AsNoTracking()
            .Single(x => x.Id == id);

        Assert.Equal(2.00m, stored.HolidayMultiplier);
    }

    [Fact]
    public async Task Update_ZeroWorkingHoursPerDay_Fails()
    {
        var created = await _service.CreateAsync(
            NewCreateDto());

        Assert.True(created.Success, created.Message);
        Assert.NotNull(created.Data);

        var id = created.Data!.Id;

        var result = await _service.UpdateAsync(
            id,
            new UpdateOvertimePolicyDto
            {
                WorkingHoursPerDay = 0
            });

        Assert.False(result.Success);
        Assert.Contains("Working hours per day", result.Message);
    }

    // =========================================================
    // IsDefault single-default integrity guards
    // =========================================================

    [Fact]
    public async Task Create_SecondDefault_ClearsIsDefaultOnExistingRow()
    {
        var first = await _service.CreateAsync(
            NewCreateDto(name: "First", isDefault: true));

        Assert.True(first.Success, first.Message);
        Assert.NotNull(first.Data);
        Assert.True(first.Data!.IsDefault);

        var second = await _service.CreateAsync(
            NewCreateDto(name: "Second", isDefault: true));

        Assert.True(second.Success, second.Message);
        Assert.NotNull(second.Data);
        Assert.True(second.Data!.IsDefault);

        var rows = _context.OvertimePolicies
            .AsNoTracking()
            .OrderBy(x => x.Id)
            .ToList();

        Assert.Equal(2, rows.Count);
        Assert.Single(rows, x => x.IsDefault);
        Assert.False(rows.Single(x => x.Name == "First").IsDefault);
        Assert.True(rows.Single(x => x.Name == "Second").IsDefault);
    }

    [Fact]
    public async Task Create_WithoutDefault_KeepsExistingDefaultIntact()
    {
        var first = await _service.CreateAsync(
            NewCreateDto(name: "First", isDefault: true));

        Assert.True(first.Success, first.Message);

        var second = await _service.CreateAsync(
            NewCreateDto(name: "Second", isDefault: false));

        Assert.True(second.Success, second.Message);
        Assert.False(second.Data!.IsDefault);

        var rows = _context.OvertimePolicies
            .AsNoTracking()
            .ToList();

        Assert.Equal(2, rows.Count);
        Assert.Single(rows, x => x.IsDefault);
        Assert.True(rows.Single(x => x.Name == "First").IsDefault);
    }

    [Fact]
    public async Task Update_SettingIsDefault_ClearsIsDefaultOnOtherRows()
    {
        var first = await _service.CreateAsync(
            NewCreateDto(name: "First", isDefault: true));

        Assert.True(first.Success, first.Message);

        var second = await _service.CreateAsync(
            NewCreateDto(name: "Second", isDefault: false));

        Assert.True(second.Success, second.Message);

        var result = await _service.UpdateAsync(
            second.Data!.Id,
            new UpdateOvertimePolicyDto
            {
                IsDefault = true
            });

        Assert.True(result.Success, result.Message);
        Assert.True(result.Data!.IsDefault);

        var rows = _context.OvertimePolicies
            .AsNoTracking()
            .ToList();

        Assert.Equal(2, rows.Count);
        Assert.Single(rows, x => x.IsDefault);
        Assert.False(rows.Single(x => x.Name == "First").IsDefault);
        Assert.True(rows.Single(x => x.Name == "Second").IsDefault);
    }

    [Fact]
    public async Task Update_ClearingIsDefault_OnOnlyDefault_Fails()
    {
        var created = await _service.CreateAsync(
            NewCreateDto(name: "Only Default", isDefault: true));

        Assert.True(created.Success, created.Message);
        Assert.NotNull(created.Data);

        var id = created.Data!.Id;

        var result = await _service.UpdateAsync(
            id,
            new UpdateOvertimePolicyDto
            {
                IsDefault = false
            });

        Assert.False(result.Success);
        Assert.Contains(
            "Cannot remove the default flag from the only default",
            result.Message);

        var stored = _context.OvertimePolicies
            .AsNoTracking()
            .Single(x => x.Id == id);

        Assert.True(stored.IsDefault);
    }

    [Fact]
    public async Task Update_ClearingIsDefault_WhenAnotherDefaultExists_Succeeds()
    {
        var first = await _service.CreateAsync(
            NewCreateDto(name: "First", isDefault: true));

        Assert.True(first.Success, first.Message);

        var second = await _service.CreateAsync(
            NewCreateDto(name: "Second", isDefault: true));

        Assert.True(second.Success, second.Message);
        Assert.True(second.Data!.IsDefault);

        var result = await _service.UpdateAsync(
            first.Data!.Id,
            new UpdateOvertimePolicyDto
            {
                IsDefault = false
            });

        Assert.True(result.Success, result.Message);
        Assert.False(result.Data!.IsDefault);

        var rows = _context.OvertimePolicies
            .AsNoTracking()
            .ToList();

        Assert.Single(rows, x => x.IsDefault);
        Assert.True(rows.Single(x => x.Name == "Second").IsDefault);
        Assert.False(rows.Single(x => x.Name == "First").IsDefault);
    }

    [Fact]
    public async Task Delete_IsDefault_Fails_AndKeepsRow()
    {
        var created = await _service.CreateAsync(
            NewCreateDto(name: "Only Default", isDefault: true));

        Assert.True(created.Success, created.Message);
        Assert.NotNull(created.Data);

        var id = created.Data!.Id;

        var result = await _service.DeleteAsync(id);

        Assert.False(result.Success);
        Assert.Contains("default overtime policy cannot be deleted", result.Message);

        var stored = _context.OvertimePolicies
            .AsNoTracking()
            .Single(x => x.Id == id);

        Assert.True(stored.IsDefault);
    }

    [Fact]
    public async Task Delete_NonDefault_WhileDefaultExists_Succeeds()
    {
        var defaultPolicy = await _service.CreateAsync(
            NewCreateDto(name: "Default", isDefault: true));

        Assert.True(defaultPolicy.Success, defaultPolicy.Message);

        var extra = await _service.CreateAsync(
            NewCreateDto(name: "Extra", isDefault: false));

        Assert.True(extra.Success, extra.Message);

        var result = await _service.DeleteAsync(extra.Data!.Id);

        Assert.True(result.Success, result.Message);

        var rows = _context.OvertimePolicies
            .AsNoTracking()
            .ToList();

        Assert.Single(rows);
        Assert.True(rows.Single().IsDefault);
    }
}
