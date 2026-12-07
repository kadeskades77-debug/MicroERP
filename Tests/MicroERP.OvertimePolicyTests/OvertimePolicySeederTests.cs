using MicroERP.Domin.Entities.Policies;
using MicroERP.Persistence;
using MicroERP.Persistence.Seed;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MicroERP.OvertimePolicyTests;

public sealed class OvertimePolicySeederTests : IDisposable
{
    private readonly ApplicationDbContext _context;

    public OvertimePolicySeederTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"overtime-policy-seeder-{Guid.NewGuid()}")
            .Options;

        _context = new ApplicationDbContext(options);
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    [Fact]
    public async Task SeedAsync_TwiceOnEmptyContext_InsertsExactlyOneRow()
    {
        await OvertimePolicySeeder.SeedAsync(_context);

        Assert.Equal(1, _context.OvertimePolicies.AsNoTracking().Count());

        await OvertimePolicySeeder.SeedAsync(_context);

        Assert.Equal(1, _context.OvertimePolicies.AsNoTracking().Count());

        var policy = _context.OvertimePolicies.AsNoTracking().Single();

        Assert.Equal("Default Overtime Policy", policy.Name);
        Assert.True(policy.IsDefault);
        Assert.True(policy.IsActive);
        Assert.Equal(1.25m, policy.NormalMultiplier);
        Assert.Equal(1.50m, policy.WeekendMultiplier);
        Assert.Equal(2.00m, policy.HolidayMultiplier);
        Assert.Equal(8, policy.WorkingHoursPerDay);
        Assert.Equal(4, policy.MaxHoursPerDay);
        Assert.True(policy.RequireApproval);
    }

    [Fact]
    public async Task SeedAsync_WhenRowsAlreadyExist_MakesNoChanges()
    {
        _context.OvertimePolicies.Add(new OvertimePolicy
        {
            Name = "Existing Policy",
            NormalMultiplier = 1.10m,
            WeekendMultiplier = 1.20m,
            HolidayMultiplier = 1.30m,
            WorkingHoursPerDay = 8,
            MaxHoursPerDay = 3,
            RequireApproval = false,
            IsDefault = false
        });

        await _context.SaveChangesAsync();

        var before = _context.OvertimePolicies.AsNoTracking().Single();

        await OvertimePolicySeeder.SeedAsync(_context);

        Assert.Equal(1, _context.OvertimePolicies.AsNoTracking().Count());

        var after = _context.OvertimePolicies.AsNoTracking().Single();

        Assert.Equal(before.Id, after.Id);
        Assert.Equal("Existing Policy", after.Name);
        Assert.Equal(1.10m, after.NormalMultiplier);
        Assert.False(after.IsDefault);
    }

    [Fact]
    public async Task SeedAsync_AfterDefaultAlreadyExists_LeavesRowUntouched()
    {
        await OvertimePolicySeeder.SeedAsync(_context);

        var before = _context.OvertimePolicies.AsNoTracking().Single();

        await OvertimePolicySeeder.SeedAsync(_context);
        await OvertimePolicySeeder.SeedAsync(_context);

        var after = _context.OvertimePolicies.AsNoTracking().Single();

        Assert.Equal(1, _context.OvertimePolicies.AsNoTracking().Count());
        Assert.Equal(before.Id, after.Id);
        Assert.Equal(before.Name, after.Name);
        Assert.Equal(before.NormalMultiplier, after.NormalMultiplier);
        Assert.True(after.IsDefault);
    }
}
