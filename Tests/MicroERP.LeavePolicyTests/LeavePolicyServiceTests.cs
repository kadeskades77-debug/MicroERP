using MicroERP.Application.Features.Leaves.EmployeeLeaveBalances.DTOs;
using MicroERP.Application.Features.Leaves.LeavePolicies.DTOs;
using MicroERP.Application.Features.Leaves.LeavePolicies.Services;
using MicroERP.Application.Features.Leaves.LeavePolicies.Validators;
using MicroERP.Domin.Enums;
using MicroERP.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MicroERP.LeavePolicyTests;

public sealed class LeavePolicyServiceTests : IDisposable
{
    private readonly ApplicationDbContext _context;
    private readonly LeavePolicyService _service;

    public LeavePolicyServiceTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"leave-policy-{Guid.NewGuid()}")
            .Options;

        _context = new ApplicationDbContext(options);

        _service = new LeavePolicyService(
            _context,
            new CreateLeavePolicyDtoValidator(),
            new UpdateLeavePolicyDtoValidator());

        var seeded = _context.LeavePolicies.ToList();

        _context.LeavePolicies.RemoveRange(seeded);

        _context.SaveChanges();
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static CreateLeavePolicyDto NewCreateDto(
        LeaveType leaveType,
        decimal daysPerMonth = 1m,
        int maximumDaysPerYear = 0,
        bool allowNegativeBalance = false,
        int maxNegativeDays = 0,
        int maximumDaysPerRequest = 0)
    {
        return new CreateLeavePolicyDto
        {
            LeaveType = leaveType,

            DaysPerMonth = daysPerMonth,

            MaximumDaysPerYear = maximumDaysPerYear,

            AllowNegativeBalance = allowNegativeBalance,

            MaxNegativeDays = maxNegativeDays,

            MaximumDaysPerRequest = maximumDaysPerRequest
        };
    }

    [Fact]
    public async Task Create_Annual_WithDaysPerMonth_ComputesMaximumDaysPerYear_AndDerivedFlags()
    {
        var result = await _service.CreateAsync(
            NewCreateDto(LeaveType.Annual, 2.5m));

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);

        var data = result.Data!;

        Assert.Equal(30, data.MaximumDaysPerYear);
        Assert.True(data.RequiresBalance);
        Assert.True(data.IsActive);

        var stored = _context.LeavePolicies
            .AsNoTracking()
            .Single(x => x.LeaveType == LeaveType.Annual);

        Assert.Equal(30, stored.MaximumDaysPerYear);
        Assert.Equal(2.5m, stored.DaysPerMonth);
        Assert.True(stored.RequiresBalance);
        Assert.True(stored.IsActive);
    }

    [Fact]
    public async Task Create_Annual_WithZeroDaysPerMonth_IsValid()
    {
        var result = await _service.CreateAsync(
            NewCreateDto(LeaveType.Annual, 0m));

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);

        var data = result.Data!;

        Assert.Equal(0, data.DaysPerMonth);
        Assert.Equal(0, data.MaximumDaysPerYear);
        Assert.True(data.RequiresBalance);
        Assert.True(data.IsActive);
    }

    [Fact]
    public async Task Create_UnknownLeaveType_Fails()
    {
        var result = await _service.CreateAsync(
            NewCreateDto(LeaveType.Unknown));

        Assert.False(result.Success);
        Assert.Contains("Leave type", result.Message);
        Assert.False(_context.LeavePolicies.AsNoTracking().Any());
    }

    [Fact]
    public async Task Create_NegativeDaysPerMonth_Fails()
    {
        var result = await _service.CreateAsync(
            NewCreateDto(LeaveType.Annual, -1m));

        Assert.False(result.Success);
        Assert.Contains("Days per month", result.Message);
        Assert.False(_context.LeavePolicies.AsNoTracking().Any());
    }

    [Fact]
    public async Task Create_DaysPerMonthWithThreeDecimalPlaces_Fails()
    {
        var result = await _service.CreateAsync(
            NewCreateDto(LeaveType.Annual, 2.505m));

        Assert.False(result.Success);
        Assert.Contains("decimal places", result.Message);
        Assert.False(_context.LeavePolicies.AsNoTracking().Any());
    }

    [Theory]
    [InlineData(LeaveType.Annual, true)]
    [InlineData(LeaveType.Sick, true)]
    [InlineData(LeaveType.Emergency, true)]
    [InlineData(LeaveType.Unpaid, false)]
    [InlineData(LeaveType.Maternity, false)]
    [InlineData(LeaveType.Paternity, false)]
    [InlineData(LeaveType.BereavementFirstDegree, false)]
    [InlineData(LeaveType.BereavementSecondDegree, false)]
    [InlineData(LeaveType.Marriage, false)]
    public async Task Create_EveryLeaveType_DerivesRequiresBalance(
        LeaveType leaveType,
        bool expectedRequiresBalance)
    {
        var result = await _service.CreateAsync(
            NewCreateDto(
                leaveType,
                daysPerMonth: 1m,
                maximumDaysPerYear: 12));

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);

        Assert.Equal(expectedRequiresBalance, result.Data!.RequiresBalance);

        var stored = _context.LeavePolicies
            .AsNoTracking()
            .Single(x => x.LeaveType == leaveType);

        Assert.Equal(expectedRequiresBalance, stored.RequiresBalance);
    }

    [Fact]
    public async Task Create_Emergency_UsesClientMaximumDaysPerYear_AndIgnoresDaysPerMonth()
    {
        var result = await _service.CreateAsync(
            NewCreateDto(
                LeaveType.Emergency,
                daysPerMonth: 5m,
                maximumDaysPerYear: 10));

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);

        var data = result.Data!;

        Assert.Equal(10, data.MaximumDaysPerYear);
        Assert.Equal(0, data.DaysPerMonth);
        Assert.True(data.RequiresBalance);

        var stored = _context.LeavePolicies
            .AsNoTracking()
            .Single(x => x.LeaveType == LeaveType.Emergency);

        Assert.Equal(10, stored.MaximumDaysPerYear);
        Assert.Equal(0, stored.DaysPerMonth);
        Assert.True(stored.RequiresBalance);
    }

    [Fact]
    public async Task Create_Unpaid_ForcesNegativeBalanceOff_EvenWhenClientAsksForIt()
    {
        var result = await _service.CreateAsync(
            NewCreateDto(
                LeaveType.Unpaid,
                allowNegativeBalance: true,
                maxNegativeDays: 5));

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);

        var data = result.Data!;

        Assert.False(data.RequiresBalance);
        Assert.False(data.AllowNegativeBalance);
        Assert.Equal(0, data.MaxNegativeDays);

        var stored = _context.LeavePolicies
            .AsNoTracking()
            .Single(x => x.LeaveType == LeaveType.Unpaid);

        Assert.False(stored.RequiresBalance);
        Assert.False(stored.AllowNegativeBalance);
        Assert.Equal(0, stored.MaxNegativeDays);
    }

    [Fact]
    public async Task Create_SpecialTypes_StoreMaximumDaysPerRequest_IncludingZero()
    {
        var marriage = await _service.CreateAsync(
            NewCreateDto(LeaveType.Marriage, maximumDaysPerRequest: 3));

        Assert.True(marriage.Success, marriage.Message);
        Assert.NotNull(marriage.Data);
        Assert.Equal(3, marriage.Data!.MaximumDaysPerRequest);

        var paternity = await _service.CreateAsync(
            NewCreateDto(LeaveType.Paternity, maximumDaysPerRequest: 0));

        Assert.True(paternity.Success, paternity.Message);
        Assert.NotNull(paternity.Data);
        Assert.Equal(0, paternity.Data!.MaximumDaysPerRequest);

        var storedMarriage = _context.LeavePolicies
            .AsNoTracking()
            .Single(x => x.LeaveType == LeaveType.Marriage);

        var storedPaternity = _context.LeavePolicies
            .AsNoTracking()
            .Single(x => x.LeaveType == LeaveType.Paternity);

        Assert.Equal(3, storedMarriage.MaximumDaysPerRequest);
        Assert.Equal(0, storedPaternity.MaximumDaysPerRequest);
        Assert.False(storedMarriage.RequiresBalance);
        Assert.False(storedPaternity.RequiresBalance);
    }

    [Fact]
    public async Task Create_Annual_AllowNegativeBalance_RequiresPositiveMaxNegativeDays()
    {
        var invalid = await _service.CreateAsync(
            NewCreateDto(
                LeaveType.Annual,
                allowNegativeBalance: true,
                maxNegativeDays: 0));

        Assert.False(invalid.Success);
        Assert.Contains("Max negative days", invalid.Message);

        var valid = await _service.CreateAsync(
            NewCreateDto(
                LeaveType.Annual,
                allowNegativeBalance: true,
                maxNegativeDays: 5));

        Assert.True(valid.Success, valid.Message);
        Assert.NotNull(valid.Data);

        Assert.True(valid.Data!.AllowNegativeBalance);
        Assert.Equal(5, valid.Data.MaxNegativeDays);

        var stored = _context.LeavePolicies
            .AsNoTracking()
            .Single(x => x.LeaveType == LeaveType.Annual);

        Assert.True(stored.AllowNegativeBalance);
        Assert.Equal(5, stored.MaxNegativeDays);
    }

    [Fact]
    public async Task Create_DuplicateLeaveType_Fails()
    {
        var first = await _service.CreateAsync(
            NewCreateDto(LeaveType.Annual));

        Assert.True(first.Success, first.Message);

        var second = await _service.CreateAsync(
            NewCreateDto(LeaveType.Annual));

        Assert.False(second.Success);
        Assert.Contains("already exists", second.Message);

        var annualRows = _context.LeavePolicies
            .AsNoTracking()
            .Where(x => x.LeaveType == LeaveType.Annual)
            .ToList();

        Assert.Single(annualRows);
    }

    [Fact]
    public async Task Update_Annual_RecomputesMaximumDaysPerYear_AndIgnoresClientValue()
    {
        var created = await _service.CreateAsync(
            NewCreateDto(LeaveType.Annual, 2m));

        Assert.True(created.Success, created.Message);
        Assert.NotNull(created.Data);

        var id = created.Data!.Id;

        Assert.Equal(24, created.Data.MaximumDaysPerYear);

        var result = await _service.UpdateAsync(
            id,
            new UpdateLeavePolicyDto
            {
                DaysPerMonth = 2.5m,
                MaximumDaysPerYear = 999
            });

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);

        Assert.Equal(30, result.Data!.MaximumDaysPerYear);
        Assert.Equal(2.5m, result.Data.DaysPerMonth);

        var stored = _context.LeavePolicies
            .AsNoTracking()
            .Single(x => x.Id == id);

        Assert.Equal(30, stored.MaximumDaysPerYear);
        Assert.Equal(2.5m, stored.DaysPerMonth);
    }

    [Fact]
    public async Task Update_AllowNegativeBalanceTrue_WithoutMaxNegativeDays_WhileStoredZero_Fails()
    {
        var created = await _service.CreateAsync(
            NewCreateDto(LeaveType.Annual, 1m));

        Assert.True(created.Success, created.Message);
        Assert.NotNull(created.Data);

        var id = created.Data!.Id;

        Assert.False(created.Data.AllowNegativeBalance);
        Assert.Equal(0, created.Data.MaxNegativeDays);

        var result = await _service.UpdateAsync(
            id,
            new UpdateLeavePolicyDto
            {
                AllowNegativeBalance = true
            });

        Assert.False(result.Success);
        Assert.Contains("Max negative days", result.Message);

        var stored = _context.LeavePolicies
            .AsNoTracking()
            .Single(x => x.Id == id);

        Assert.False(stored.AllowNegativeBalance);
        Assert.Equal(0, stored.MaxNegativeDays);
    }

    [Fact]
    public async Task Update_DisablingNegativeBalance_ClearsMaxNegativeDaysToZero()
    {
        var created = await _service.CreateAsync(
            NewCreateDto(
                LeaveType.Annual,
                1m,
                allowNegativeBalance: true,
                maxNegativeDays: 5));

        Assert.True(created.Success, created.Message);
        Assert.NotNull(created.Data);

        var id = created.Data!.Id;

        Assert.Equal(5, created.Data.MaxNegativeDays);

        var result = await _service.UpdateAsync(
            id,
            new UpdateLeavePolicyDto
            {
                AllowNegativeBalance = false
            });

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);

        Assert.False(result.Data!.AllowNegativeBalance);
        Assert.Equal(0, result.Data.MaxNegativeDays);

        var stored = _context.LeavePolicies
            .AsNoTracking()
            .Single(x => x.Id == id);

        Assert.False(stored.AllowNegativeBalance);
        Assert.Equal(0, stored.MaxNegativeDays);
    }

    [Fact]
    public async Task Update_Unpaid_WithNegativeBalanceRequest_ForcesStoredValuesOff()
    {
        var created = await _service.CreateAsync(
            NewCreateDto(LeaveType.Unpaid));

        Assert.True(created.Success, created.Message);
        Assert.NotNull(created.Data);

        var id = created.Data!.Id;

        var result = await _service.UpdateAsync(
            id,
            new UpdateLeavePolicyDto
            {
                AllowNegativeBalance = true,
                MaxNegativeDays = 5
            });

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);

        Assert.False(result.Data!.AllowNegativeBalance);
        Assert.Equal(0, result.Data.MaxNegativeDays);

        var stored = _context.LeavePolicies
            .AsNoTracking()
            .Single(x => x.Id == id);

        Assert.False(stored.AllowNegativeBalance);
        Assert.Equal(0, stored.MaxNegativeDays);
    }

    [Fact]
    public async Task Update_IsActive_Persists_AndOmittedValueKeepsStoredState()
    {
        var created = await _service.CreateAsync(
            NewCreateDto(LeaveType.Annual));

        Assert.True(created.Success, created.Message);
        Assert.NotNull(created.Data);

        var id = created.Data!.Id;

        Assert.True(created.Data.IsActive);

        var deactivate = await _service.UpdateAsync(
            id,
            new UpdateLeavePolicyDto
            {
                IsActive = false
            });

        Assert.True(deactivate.Success, deactivate.Message);
        Assert.NotNull(deactivate.Data);
        Assert.False(deactivate.Data!.IsActive);

        var omit = await _service.UpdateAsync(
            id,
            new UpdateLeavePolicyDto
            {
                DaysPerMonth = 1m
            });

        Assert.True(omit.Success, omit.Message);
        Assert.NotNull(omit.Data);
        Assert.False(omit.Data!.IsActive);

        var stored = _context.LeavePolicies
            .AsNoTracking()
            .Single(x => x.Id == id);

        Assert.False(stored.IsActive);
    }

    [Fact]
    public async Task Update_Special_MaximumDaysPerRequest_IsApplied()
    {
        var created = await _service.CreateAsync(
            NewCreateDto(LeaveType.Marriage, maximumDaysPerRequest: 3));

        Assert.True(created.Success, created.Message);
        Assert.NotNull(created.Data);

        var id = created.Data!.Id;

        Assert.Equal(3, created.Data.MaximumDaysPerRequest);

        var result = await _service.UpdateAsync(
            id,
            new UpdateLeavePolicyDto
            {
                MaximumDaysPerRequest = 7
            });

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);
        Assert.Equal(7, result.Data!.MaximumDaysPerRequest);

        var stored = _context.LeavePolicies
            .AsNoTracking()
            .Single(x => x.Id == id);

        Assert.Equal(7, stored.MaximumDaysPerRequest);
    }

    [Fact]
    public async Task GetById_And_GetAll_ContainLeaveTypeNameIsActiveAndMaximumDaysPerRequest()
    {
        var created = await _service.CreateAsync(
            NewCreateDto(LeaveType.Sick, 2m, maximumDaysPerRequest: 4));

        Assert.True(created.Success, created.Message);
        Assert.NotNull(created.Data);

        var id = created.Data!.Id;

        var byId = await _service.GetByIdAsync(id);

        Assert.True(byId.Success, byId.Message);
        Assert.NotNull(byId.Data);

        var byIdData = byId.Data!;

        Assert.Equal("Sick", byIdData.LeaveTypeName);
        Assert.Equal("Sick", byIdData.LeaveType);
        Assert.Equal((int)LeaveType.Sick, byIdData.LeaveTypeId);
        Assert.True(byIdData.IsActive);
        Assert.Equal(4, byIdData.MaximumDaysPerRequest);
        Assert.True(byIdData.RequiresBalance);
        Assert.Equal(24, byIdData.MaximumDaysPerYear);

        var all = await _service.GetAllAsync();

        Assert.True(all.Success, all.Message);
        Assert.NotNull(all.Data);

        var item = Assert.Single(
            all.Data!,
            x => x.Id == id);

        Assert.Equal("Sick", item.LeaveTypeName);
        Assert.Equal("Sick", item.LeaveType);
        Assert.True(item.IsActive);
        Assert.Equal(4, item.MaximumDaysPerRequest);
        Assert.True(item.RequiresBalance);
    }

    [Fact]
    public async Task Update_UnknownId_Fails()
    {
        var result = await _service.UpdateAsync(
            999999,
            new UpdateLeavePolicyDto
            {
                IsActive = false
            });

        Assert.False(result.Success);
        Assert.Contains("not found", result.Message);
    }

    [Fact]
    public async Task Update_NegativeMaximumDaysPerRequest_Fails()
    {
        var created = await _service.CreateAsync(
            NewCreateDto(LeaveType.Marriage, maximumDaysPerRequest: 3));

        Assert.True(created.Success, created.Message);
        Assert.NotNull(created.Data);

        var id = created.Data!.Id;

        var result = await _service.UpdateAsync(
            id,
            new UpdateLeavePolicyDto
            {
                MaximumDaysPerRequest = -1
            });

        Assert.False(result.Success);
        Assert.Contains("Maximum days per request", result.Message);

        var stored = _context.LeavePolicies
            .AsNoTracking()
            .Single(x => x.Id == id);

        Assert.Equal(3, stored.MaximumDaysPerRequest);
    }

    [Fact]
    public async Task Update_DaysPerMonthWithThreeDecimalPlaces_Fails()
    {
        var created = await _service.CreateAsync(
            NewCreateDto(LeaveType.Annual, 2m));

        Assert.True(created.Success, created.Message);
        Assert.NotNull(created.Data);

        var id = created.Data!.Id;

        var result = await _service.UpdateAsync(
            id,
            new UpdateLeavePolicyDto
            {
                DaysPerMonth = 2.505m
            });

        Assert.False(result.Success);
        Assert.Contains("decimal places", result.Message);

        var stored = _context.LeavePolicies
            .AsNoTracking()
            .Single(x => x.Id == id);

        Assert.Equal(2m, stored.DaysPerMonth);
        Assert.Equal(24, stored.MaximumDaysPerYear);
    }

    [Fact]
    public async Task GetById_UnknownId_Fails()
    {
        var result = await _service.GetByIdAsync(999999);

        Assert.False(result.Success);
        Assert.Contains("not found", result.Message);
    }

    [Fact]
    public async Task Create_Sick_WithClientMaximumDaysPerYear_IgnoresClientValue()
    {
        var result = await _service.CreateAsync(
            NewCreateDto(LeaveType.Sick, 1.5m, maximumDaysPerYear: 999));

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);

        Assert.Equal(18, result.Data!.MaximumDaysPerYear);

        var stored = _context.LeavePolicies
            .AsNoTracking()
            .Single(x => x.LeaveType == LeaveType.Sick);

        Assert.Equal(18, stored.MaximumDaysPerYear);
    }

    [Fact]
    public async Task Create_UnpaidAndSpecial_WithClientMaximumDaysPerYear_StoresZero()
    {
        var unpaid = await _service.CreateAsync(
            NewCreateDto(LeaveType.Unpaid, maximumDaysPerYear: 55));

        Assert.True(unpaid.Success, unpaid.Message);
        Assert.NotNull(unpaid.Data);
        Assert.Equal(0, unpaid.Data!.MaximumDaysPerYear);

        var storedUnpaid = _context.LeavePolicies
            .AsNoTracking()
            .Single(x => x.LeaveType == LeaveType.Unpaid);

        Assert.Equal(0, storedUnpaid.MaximumDaysPerYear);

        var marriage = await _service.CreateAsync(
            NewCreateDto(LeaveType.Marriage, maximumDaysPerYear: 77,
                maximumDaysPerRequest: 3));

        Assert.True(marriage.Success, marriage.Message);
        Assert.NotNull(marriage.Data);
        Assert.Equal(0, marriage.Data!.MaximumDaysPerYear);
        Assert.Equal(3, marriage.Data!.MaximumDaysPerRequest);

        var storedMarriage = _context.LeavePolicies
            .AsNoTracking()
            .Single(x => x.LeaveType == LeaveType.Marriage);

        Assert.Equal(0, storedMarriage.MaximumDaysPerYear);
        Assert.Equal(3, storedMarriage.MaximumDaysPerRequest);
    }
}
