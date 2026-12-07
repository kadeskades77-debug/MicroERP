using MicroERP.Application.Common.Interfaces;
using MicroERP.Domin.Entities.EmployeeLeaves;
using Xunit;

namespace MicroERP.CarryForwardTests;

public sealed class CarryForwardModelMetadataTests : IDisposable
{
    private readonly CarryForwardTestHarness _harness = new();

    public void Dispose()
    {
        _harness.Dispose();
    }


    [Fact]
    public void CarryForward_UniqueIndex_OnEmployeeSourceYearLeaveType()
    {
        var entity = _harness.Context.Model
            .FindEntityType(typeof(EmployeeLeaveCarryForward));

        Assert.NotNull(entity);

        var uniqueIndex = entity!.GetIndexes().SingleOrDefault(x =>
            x.IsUnique &&
            x.Properties.Select(p => p.Name).SequenceEqual(
                new[] { "EmployeeId", "SourceYear", "LeaveType" }));

        Assert.NotNull(uniqueIndex);
        Assert.True(uniqueIndex!.IsUnique);
    }

    [Fact]
    public void CarryForward_ConsumedDays_IsConcurrencyToken()
    {
        var entity = _harness.Context.Model
            .FindEntityType(typeof(EmployeeLeaveCarryForward));

        Assert.NotNull(entity);

        var property = entity!.FindProperty(
            nameof(EmployeeLeaveCarryForward.ConsumedDays));

        Assert.NotNull(property);
        Assert.True(property!.IsConcurrencyToken);
    }

    [Fact]
    public void CarryForward_ExpiredDays_Exists_AsRealColumn()
    {
        var entity = _harness.Context.Model
            .FindEntityType(typeof(EmployeeLeaveCarryForward));

        Assert.NotNull(entity);

        var property = entity!.FindProperty(
            nameof(EmployeeLeaveCarryForward.ExpiredDays));

        Assert.NotNull(property);
        Assert.False(property!.IsShadowProperty());
    }

    [Fact]
    public void Allocation_UniqueIndex_OnLeaveSourceYearCarryForward()
    {
        var entity = _harness.Context.Model
            .FindEntityType(typeof(EmployeeLeaveConsumptionAllocation));

        Assert.NotNull(entity);

        var uniqueIndex = entity!.GetIndexes().SingleOrDefault(x =>
            x.IsUnique &&
            x.Properties.Select(p => p.Name).SequenceEqual(
                new[]
                {
                    "EmployeeLeaveId",
                    "LeaveConsumptionSource",
                    "Year",
                    "CarryForwardId"
                }));

        Assert.NotNull(uniqueIndex);
        Assert.True(uniqueIndex!.IsUnique);
    }

    [Fact]
    public void BothEntities_AreExposedAsDbSets()
    {
        Assert.NotNull(_harness.Context.EmployeeLeaveCarryForwards);
        Assert.NotNull(
            _harness.Context.EmployeeLeaveConsumptionAllocations);

        IApplicationDbContext dbContext = _harness.Context;
        Assert.NotNull(dbContext.EmployeeLeaveCarryForwards);
        Assert.NotNull(dbContext.EmployeeLeaveConsumptionAllocations);

        var model = _harness.Context.Model;
        Assert.NotNull(
            model.FindEntityType(typeof(EmployeeLeaveCarryForward)));
        Assert.NotNull(
            model.FindEntityType(
                typeof(EmployeeLeaveConsumptionAllocation)));

        Assert.NotNull(dbContext.Set<EmployeeLeaveCarryForward>());
        Assert.NotNull(
            dbContext.Set<EmployeeLeaveConsumptionAllocation>());
    }

    [Fact]
    public void RemainingDays_ClampsAtZero()
    {
        var row = new EmployeeLeaveCarryForward
        {
            ApprovedDays = 10,
            ConsumedDays = 4,
            ExpiredDays = 2
        };

        Assert.Equal(4, row.RemainingDays);

        row.ConsumedDays = 8;
        row.ExpiredDays = 5;

        // Never goes negative.
        Assert.Equal(0, row.RemainingDays);

        row.ApprovedDays = null;
        row.ConsumedDays = 0;
        row.ExpiredDays = 0;

        Assert.Equal(0, row.RemainingDays);
    }
}
