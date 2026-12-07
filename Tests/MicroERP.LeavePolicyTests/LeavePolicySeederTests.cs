using MicroERP.Domin.Enums;
using MicroERP.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MicroERP.LeavePolicyTests;

/// <summary>
/// Regression guards for LeavePolicySeeder: seeded policy ids must stay
/// strictly positive (the historical -1..-9 negative ids forced the
/// frontend to widen its id validator and broke Edit navigation). The
/// Id == LeaveType alignment is the contract the id migration
/// 20261122000000_MigrateLeavePolicySeededIdsToPositive relies on when
/// moving existing rows from -N to N.
/// </summary>
public sealed class LeavePolicySeederTests : IDisposable
{
    private readonly ApplicationDbContext _context;

    public LeavePolicySeederTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"leave-policy-seeder-{Guid.NewGuid()}")
            .Options;

        _context = new ApplicationDbContext(options);

        // Applies the HasData seed model to the InMemory store
        // (same pattern as SpecialLeaveTestHarness).
        _context.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    [Fact]
    public void SeededLeavePolicies_HaveOnlyPositiveIds()
    {
        var policies = _context.LeavePolicies
            .AsNoTracking()
            .ToList();

        Assert.Equal(9, policies.Count);
        Assert.All(
            policies,
            policy => Assert.True(
                policy.Id > 0,
                $"LeavePolicy {policy.LeaveType} has non-positive Id {policy.Id}"));
        Assert.Equal(
            Enumerable.Range(1, 9),
            policies.Select(policy => policy.Id).OrderBy(id => id));
    }

    [Fact]
    public void SeededLeavePolicies_IdMatchesLeaveType()
    {
        var policies = _context.LeavePolicies
            .AsNoTracking()
            .ToList();

        Assert.Equal(9, policies.Count);
        Assert.Equal(
            9,
            policies.Select(policy => policy.LeaveType).Distinct().Count());
        Assert.DoesNotContain(
            policies,
            policy => policy.LeaveType == LeaveType.Unknown);

        foreach (var policy in policies)
        {
            Assert.Equal((int)policy.LeaveType, policy.Id);
        }
    }

    [Fact]
    public void SeededSpecialLeavePolicies_MaximumDaysPerYear_IsZero()
    {
        var policies = _context.LeavePolicies
            .AsNoTracking()
            .ToList();

        Assert.Equal(9, policies.Count);

        // Special leave types carry no annual cap; the per-request cap
        // (MaximumDaysPerRequest, seeded 0) is the governing limit.
        var specialTypes = new[]
        {
            LeaveType.Maternity,
            LeaveType.Paternity,
            LeaveType.BereavementFirstDegree,
            LeaveType.BereavementSecondDegree,
            LeaveType.Marriage
        };

        foreach (var type in specialTypes)
        {
            var policy = policies.Single(x => x.LeaveType == type);
            Assert.Equal(0, policy.MaximumDaysPerYear);
        }

        // Non-special seeded values are unchanged.
        Assert.Equal(
            30,
            policies.Single(x => x.LeaveType == LeaveType.Annual)
                .MaximumDaysPerYear);
        Assert.Equal(
            22,
            policies.Single(x => x.LeaveType == LeaveType.Sick)
                .MaximumDaysPerYear);
        Assert.Equal(
            10,
            policies.Single(x => x.LeaveType == LeaveType.Emergency)
                .MaximumDaysPerYear);
        Assert.Equal(
            0,
            policies.Single(x => x.LeaveType == LeaveType.Unpaid)
                .MaximumDaysPerYear);
    }
}
