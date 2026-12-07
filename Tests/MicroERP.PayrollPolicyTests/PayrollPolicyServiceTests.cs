using MicroERP.Application.Features.Payrolls.PayrollPolicies.DTOs;
using MicroERP.Application.Features.Payrolls.PayrollPolicies.Services;
using MicroERP.Application.Features.Payrolls.PayrollPolicies.Validators;
using MicroERP.Domin.Enums;
using MicroERP.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MicroERP.PayrollPolicyTests;

public sealed class PayrollPolicyServiceTests : IDisposable
{
    private readonly ApplicationDbContext _context;
    private readonly PayrollPolicyService _service;

    public PayrollPolicyServiceTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"payroll-policy-{Guid.NewGuid()}")
            .Options;

        _context = new ApplicationDbContext(options);

        _service = new PayrollPolicyService(
            _context,
            new CreatePayrollPolicyDtoValidator(),
            new UpdatePayrollPolicyDtoValidator());

        var seeded = _context.PayrollPolicys.ToList();

        _context.PayrollPolicys.RemoveRange(seeded);

        _context.SaveChanges();
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static CreatePayrollPolicyDto NewCreateDto(
        string name = "Standard Payroll Policy",
        int workingDays = 26,
        int workingMinutesPerDay = 480,
        int monthlyFreeMinutes = 60,
        decimal absentDeductionFactor = 1m,
        bool enablePartialAttendanceDeduction = true,
        PartialAttendanceCalculationType calculationType =
            PartialAttendanceCalculationType.ByPercentage,
        decimal withPermissionPercentage = 50m,
        decimal withoutPermissionPercentage = 75m,
        decimal withPermissionDeductionFactor = 0.50m,
        decimal withoutPermissionDeductionFactor = 0.75m,
        bool isDefault = false)
    {
        return new CreatePayrollPolicyDto
        {
            Name = name,

            WorkingDays = workingDays,

            WorkingMinutesPerDay = workingMinutesPerDay,

            MonthlyFreeMinutes = monthlyFreeMinutes,

            AbsentDeductionFactor = absentDeductionFactor,

            EnablePartialAttendanceDeduction = enablePartialAttendanceDeduction,

            PartialAttendanceCalculationType = calculationType,

            PartialAttendanceWithPermissionPercentage = withPermissionPercentage,

            PartialAttendanceWithoutPermissionPercentage = withoutPermissionPercentage,

            PartialAttendanceWithPermissionDeductionFactor = withPermissionDeductionFactor,

            PartialAttendanceWithoutPermissionDeductionFactor = withoutPermissionDeductionFactor,

            IsDefault = isDefault
        };
    }

    private int CountDefaults()
    {
        return _context.PayrollPolicys
            .AsNoTracking()
            .Count(x => x.IsDefault);
    }

    // =========================================================
    // CRUD happy paths
    // =========================================================

    [Fact]
    public async Task Create_HappyPath_PersistsAllFields()
    {
        var result = await _service.CreateAsync(
            NewCreateDto(isDefault: true));

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);

        var data = result.Data!;

        Assert.True(data.Id > 0);
        Assert.Equal("Standard Payroll Policy", data.Name);
        Assert.Equal(26, data.WorkingDays);
        Assert.Equal(480, data.WorkingMinutesPerDay);
        Assert.Equal(60, data.MonthlyFreeMinutes);
        Assert.Equal(1m, data.AbsentDeductionFactor);
        Assert.True(data.EnablePartialAttendanceDeduction);
        Assert.Equal(
            PartialAttendanceCalculationType.ByPercentage,
            data.PartialAttendanceCalculationType);
        Assert.Equal(
            (int)PartialAttendanceCalculationType.ByPercentage,
            data.PartialAttendanceCalculationTypeId);
        Assert.Equal(
            "ByPercentage",
            data.PartialAttendanceCalculationTypeName);
        Assert.Equal(50m, data.PartialAttendanceWithPermissionPercentage);
        Assert.Equal(75m, data.PartialAttendanceWithoutPermissionPercentage);
        Assert.Equal(0.50m, data.PartialAttendanceWithPermissionDeductionFactor);
        Assert.Equal(0.75m, data.PartialAttendanceWithoutPermissionDeductionFactor);
        Assert.True(data.IsDefault);
        Assert.True(data.IsActive);

        var stored = _context.PayrollPolicys
            .AsNoTracking()
            .Single(x => x.Id == data.Id);

        Assert.Equal("Standard Payroll Policy", stored.Name);
        Assert.Equal(26, stored.WorkingDays);
        Assert.True(stored.IsDefault);
        Assert.True(stored.IsActive);
    }

    [Fact]
    public async Task GetById_And_GetAll_ReturnCreatedPolicy()
    {
        var created = await _service.CreateAsync(
            NewCreateDto(name: "Read Back Policy"));

        Assert.True(created.Success, created.Message);
        Assert.NotNull(created.Data);

        var id = created.Data!.Id;

        var byId = await _service.GetByIdAsync(id);

        Assert.True(byId.Success, byId.Message);
        Assert.NotNull(byId.Data);
        Assert.Equal("Read Back Policy", byId.Data!.Name);

        var all = await _service.GetAllAsync();

        Assert.True(all.Success, all.Message);
        Assert.NotNull(all.Data);

        var item = Assert.Single(
            all.Data!,
            x => x.Id == id);

        Assert.Equal("Read Back Policy", item.Name);
    }

    [Fact]
    public async Task Update_HappyPath_AppliesProvidedFields_AndKeepsOmittedOnes()
    {
        var created = await _service.CreateAsync(
            NewCreateDto());

        Assert.True(created.Success, created.Message);
        Assert.NotNull(created.Data);

        var id = created.Data!.Id;

        var result = await _service.UpdateAsync(
            id,
            new UpdatePayrollPolicyDto
            {
                Name = "Updated Policy",
                WorkingDays = 30,
                AbsentDeductionFactor = 2.5m,
                IsActive = false
            });

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);

        Assert.Equal("Updated Policy", result.Data!.Name);
        Assert.Equal(30, result.Data.WorkingDays);
        Assert.Equal(2.5m, result.Data.AbsentDeductionFactor);
        Assert.False(result.Data.IsActive);

        // Omitted values keep their stored state.
        Assert.Equal(480, result.Data.WorkingMinutesPerDay);
        Assert.Equal(60, result.Data.MonthlyFreeMinutes);
        Assert.True(result.Data.EnablePartialAttendanceDeduction);
        Assert.Equal(
            PartialAttendanceCalculationType.ByPercentage,
            result.Data.PartialAttendanceCalculationType);

        var stored = _context.PayrollPolicys
            .AsNoTracking()
            .Single(x => x.Id == id);

        Assert.Equal("Updated Policy", stored.Name);
        Assert.Equal(30, stored.WorkingDays);
        Assert.Equal(2.5m, stored.AbsentDeductionFactor);
        Assert.False(stored.IsActive);
        Assert.Equal(480, stored.WorkingMinutesPerDay);
    }

    [Fact]
    public async Task Delete_NonDefault_Succeeds_AndRemovesRow()
    {
        var created = await _service.CreateAsync(
            NewCreateDto(name: "Deletable", isDefault: false));

        Assert.True(created.Success, created.Message);
        Assert.NotNull(created.Data);

        var id = created.Data!.Id;

        var result = await _service.DeleteAsync(id);

        Assert.True(result.Success, result.Message);

        Assert.False(
            _context.PayrollPolicys
                .AsNoTracking()
                .Any(x => x.Id == id));
    }

    // =========================================================
    // Validation failures
    // =========================================================

    [Fact]
    public async Task Create_EmptyName_Fails()
    {
        var result = await _service.CreateAsync(
            NewCreateDto(name: ""));

        Assert.False(result.Success);
        Assert.Contains("Name is required", result.Message);
        Assert.False(_context.PayrollPolicys.AsNoTracking().Any());
    }

    [Fact]
    public async Task Create_NameOver100Characters_Fails()
    {
        var result = await _service.CreateAsync(
            NewCreateDto(name: new string('x', 101)));

        Assert.False(result.Success);
        Assert.Contains("100 characters", result.Message);
        Assert.False(_context.PayrollPolicys.AsNoTracking().Any());
    }

    [Fact]
    public async Task Create_ZeroWorkingDays_Fails()
    {
        var result = await _service.CreateAsync(
            NewCreateDto(workingDays: 0));

        Assert.False(result.Success);
        Assert.Contains("Working days", result.Message);
        Assert.False(_context.PayrollPolicys.AsNoTracking().Any());
    }

    [Fact]
    public async Task Create_ZeroWorkingMinutesPerDay_Fails()
    {
        var result = await _service.CreateAsync(
            NewCreateDto(workingMinutesPerDay: 0));

        Assert.False(result.Success);
        Assert.Contains("Working minutes per day", result.Message);
        Assert.False(_context.PayrollPolicys.AsNoTracking().Any());
    }

    [Fact]
    public async Task Create_NegativeMonthlyFreeMinutes_Fails()
    {
        var result = await _service.CreateAsync(
            NewCreateDto(monthlyFreeMinutes: -1));

        Assert.False(result.Success);
        Assert.Contains("Monthly free minutes", result.Message);
        Assert.False(_context.PayrollPolicys.AsNoTracking().Any());
    }

    [Fact]
    public async Task Create_NegativeAbsentDeductionFactor_Fails()
    {
        var result = await _service.CreateAsync(
            NewCreateDto(absentDeductionFactor: -0.5m));

        Assert.False(result.Success);
        Assert.Contains("Absent deduction factor", result.Message);
        Assert.False(_context.PayrollPolicys.AsNoTracking().Any());
    }

    [Fact]
    public async Task Create_AbsentDeductionFactorWithThreeDecimalPlaces_Fails()
    {
        var result = await _service.CreateAsync(
            NewCreateDto(absentDeductionFactor: 1.235m));

        Assert.False(result.Success);
        Assert.Contains("decimal places", result.Message);
        Assert.False(_context.PayrollPolicys.AsNoTracking().Any());
    }

    [Fact]
    public async Task Create_InvalidPartialAttendanceCalculationType_Fails()
    {
        var result = await _service.CreateAsync(
            NewCreateDto(calculationType: (PartialAttendanceCalculationType)99));

        Assert.False(result.Success);
        Assert.Contains(
            "Invalid partial attendance calculation type",
            result.Message);
        Assert.False(_context.PayrollPolicys.AsNoTracking().Any());
    }

    [Fact]
    public async Task Create_PercentageWithThreeDecimalPlaces_Fails()
    {
        var result = await _service.CreateAsync(
            NewCreateDto(withPermissionPercentage: 50.505m));

        Assert.False(result.Success);
        Assert.Contains("decimal places", result.Message);
        Assert.False(_context.PayrollPolicys.AsNoTracking().Any());
    }

    [Fact]
    public async Task Create_NegativePercentage_Fails()
    {
        var result = await _service.CreateAsync(
            NewCreateDto(withoutPermissionPercentage: -1m));

        Assert.False(result.Success);
        Assert.Contains(
            "Partial attendance percentage without permission",
            result.Message);
        Assert.False(_context.PayrollPolicys.AsNoTracking().Any());
    }

    [Fact]
    public async Task Update_InvalidWorkingDays_Fails_AndKeepsStoredValue()
    {
        var created = await _service.CreateAsync(
            NewCreateDto());

        Assert.True(created.Success, created.Message);
        Assert.NotNull(created.Data);

        var id = created.Data!.Id;

        var result = await _service.UpdateAsync(
            id,
            new UpdatePayrollPolicyDto
            {
                WorkingDays = 0
            });

        Assert.False(result.Success);
        Assert.Contains("Working days", result.Message);

        var stored = _context.PayrollPolicys
            .AsNoTracking()
            .Single(x => x.Id == id);

        Assert.Equal(26, stored.WorkingDays);
    }

    [Fact]
    public async Task Update_InvalidCalculationType_Fails()
    {
        var created = await _service.CreateAsync(
            NewCreateDto());

        Assert.True(created.Success, created.Message);
        Assert.NotNull(created.Data);

        var id = created.Data!.Id;

        var result = await _service.UpdateAsync(
            id,
            new UpdatePayrollPolicyDto
            {
                PartialAttendanceCalculationType = (PartialAttendanceCalculationType)0
            });

        Assert.False(result.Success);
        Assert.Contains(
            "Invalid partial attendance calculation type",
            result.Message);

        var stored = _context.PayrollPolicys
            .AsNoTracking()
            .Single(x => x.Id == id);

        Assert.Equal(
            PartialAttendanceCalculationType.ByPercentage,
            stored.PartialAttendanceCalculationType);
    }

    [Fact]
    public async Task GetById_UnknownId_Fails()
    {
        var result = await _service.GetByIdAsync(999999);

        Assert.False(result.Success);
        Assert.Contains("not found", result.Message);
    }

    [Fact]
    public async Task Update_UnknownId_Fails()
    {
        var result = await _service.UpdateAsync(
            999999,
            new UpdatePayrollPolicyDto
            {
                Name = "Nope"
            });

        Assert.False(result.Success);
        Assert.Contains("not found", result.Message);
    }

    [Fact]
    public async Task Delete_UnknownId_Fails()
    {
        var result = await _service.DeleteAsync(999999);

        Assert.False(result.Success);
        Assert.Contains("not found", result.Message);
    }

    // =========================================================
    // IsDefault single-default integrity guards
    // =========================================================

    [Fact]
    public async Task Create_SecondDefault_ClearsIsDefaultOnEarlierRows()
    {
        var first = await _service.CreateAsync(
            NewCreateDto(name: "First Default", isDefault: true));

        Assert.True(first.Success, first.Message);
        Assert.Equal(1, CountDefaults());

        var second = await _service.CreateAsync(
            NewCreateDto(name: "Second Default", isDefault: true));

        Assert.True(second.Success, second.Message);
        Assert.NotNull(second.Data);
        Assert.True(second.Data!.IsDefault);

        Assert.Equal(1, CountDefaults());

        var firstStored = _context.PayrollPolicys
            .AsNoTracking()
            .Single(x => x.Id == first.Data!.Id);

        Assert.False(firstStored.IsDefault);

        var secondStored = _context.PayrollPolicys
            .AsNoTracking()
            .Single(x => x.Id == second.Data.Id);

        Assert.True(secondStored.IsDefault);
    }

    [Fact]
    public async Task Update_SettingDefault_ClearsIsDefaultOnOtherRows()
    {
        var first = await _service.CreateAsync(
            NewCreateDto(name: "Original Default", isDefault: true));

        Assert.True(first.Success, first.Message);

        var second = await _service.CreateAsync(
            NewCreateDto(name: "Challenger", isDefault: false));

        Assert.True(second.Success, second.Message);
        Assert.Equal(1, CountDefaults());

        var result = await _service.UpdateAsync(
            second.Data!.Id,
            new UpdatePayrollPolicyDto
            {
                IsDefault = true
            });

        Assert.True(result.Success, result.Message);
        Assert.True(result.Data!.IsDefault);
        Assert.Equal(1, CountDefaults());

        var firstStored = _context.PayrollPolicys
            .AsNoTracking()
            .Single(x => x.Id == first.Data!.Id);

        Assert.False(firstStored.IsDefault);

        var secondStored = _context.PayrollPolicys
            .AsNoTracking()
            .Single(x => x.Id == second.Data.Id);

        Assert.True(secondStored.IsDefault);
    }

    [Fact]
    public async Task Update_ClearingIsDefaultOnOnlyDefault_Fails()
    {
        var created = await _service.CreateAsync(
            NewCreateDto(name: "Sole Default", isDefault: true));

        Assert.True(created.Success, created.Message);
        Assert.Equal(1, CountDefaults());

        var id = created.Data!.Id;

        var result = await _service.UpdateAsync(
            id,
            new UpdatePayrollPolicyDto
            {
                IsDefault = false
            });

        Assert.False(result.Success);
        Assert.Contains("only default policy", result.Message);

        var stored = _context.PayrollPolicys
            .AsNoTracking()
            .Single(x => x.Id == id);

        Assert.True(stored.IsDefault);
        Assert.Equal(1, CountDefaults());
    }

    [Fact]
    public async Task Delete_Default_Fails_AndKeepsRow()
    {
        var created = await _service.CreateAsync(
            NewCreateDto(name: "Untouchable Default", isDefault: true));

        Assert.True(created.Success, created.Message);
        Assert.NotNull(created.Data);

        var id = created.Data!.Id;

        var result = await _service.DeleteAsync(id);

        Assert.False(result.Success);
        Assert.Contains("default payroll policy", result.Message);

        Assert.True(
            _context.PayrollPolicys
                .AsNoTracking()
                .Any(x => x.Id == id));

        Assert.Equal(1, CountDefaults());
    }

    [Fact]
    public async Task Create_WithoutDefault_ThenDeleteNonDefault_LeavesNoDefault_ButServiceAllowsIt()
    {
        // Integrity guards only protect an EXISTING default; ordinary
        // non-default rows stay freely deletable.
        var created = await _service.CreateAsync(
            NewCreateDto(name: "Ordinary", isDefault: false));

        Assert.True(created.Success, created.Message);

        var result = await _service.DeleteAsync(created.Data!.Id);

        Assert.True(result.Success, result.Message);
        Assert.Equal(0, CountDefaults());
    }
}
