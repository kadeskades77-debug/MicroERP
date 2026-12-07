using Microsoft.EntityFrameworkCore;
using MicroERP.Application.Features.Employees.DTOs;
using MicroERP.Application.Features.Positions.DTOs;
using MicroERP.Domin.Enums;
using Xunit;
using Xunit.Abstractions;

namespace MicroERP.ConcurrencyTests;

[Collection("SqlServerTests")]
public sealed class ConcurrencyMatrixTests : IClassFixture<TestEnvironment>
{
    private readonly TestEnvironment _environment;

    private readonly ITestOutputHelper _output;

    public ConcurrencyMatrixTests(
        TestEnvironment environment,
        ITestOutputHelper output)
    {
        _environment = environment;
        _output = output;
    }

    // =========================================================
    // A. SingleCompanyWide
    // =========================================================

    [Fact]
    public async Task A_CompanyWide_TwoCompetingAssigns_ExactlyOneSucceeds()
    {
        await using var setup = _environment.CreateActor();
        await SeedHelper.EnsureEmployeePermissionGroupAsync(setup.Context);

        var tag = SeedHelper.NextTag();
        var department1 = await SeedHelper.CreateDepartmentAsync(setup.Context, SeedHelper.NextTag());
        var department2 = await SeedHelper.CreateDepartmentAsync(setup.Context, SeedHelper.NextTag());
        var position = await SeedHelper.CreatePositionAsync(
            setup.Context, tag, PositionAssignmentType.SingleCompanyWide);
        var employee1 = await SeedHelper.CreateEmployeeAsync(setup.Context, department1, null, SeedHelper.NextTag());
        var employee2 = await SeedHelper.CreateEmployeeAsync(setup.Context, department2, null, SeedHelper.NextTag());

        await using var actor1 = _environment.CreateActor();
        await using var actor2 = _environment.CreateActor();

        var outcomes = await ConcurrencyGate.RunConcurrently(
            () => actor1.PositionService.AssignEmployeeAsync(position.Id, employee1.Id),
            () => actor2.PositionService.AssignEmployeeAsync(position.Id, employee2.Id));

        ConcurrencyGate.AssertExecutedConcurrently(outcomes[0], outcomes[1]);

        var successes = outcomes.Count(o => o.Value.Success);
        _output.WriteLine(
            $"A: op1={outcomes[0].Value.Success}:{outcomes[0].Value.Message} ({outcomes[0].ElapsedMs}ms); " +
            $"op2={outcomes[1].Value.Success}:{outcomes[1].Value.Message} ({outcomes[1].ElapsedMs}ms)");

        Assert.Equal(1, successes);

        await using var verify = _environment.CreateActor();
        var occupants = await SeedHelper.OccupantCountAsync(verify.Context, position.Id);
        Assert.Equal(1, occupants);
    }

    // =========================================================
    // B. SinglePerDepartment
    // =========================================================

    [Fact]
    public async Task B1_PerDepartment_SameDepartment_Compete_ExactlyOneSucceeds()
    {
        await using var setup = _environment.CreateActor();
        await SeedHelper.EnsureEmployeePermissionGroupAsync(setup.Context);

        var tag = SeedHelper.NextTag();
        var department = await SeedHelper.CreateDepartmentAsync(setup.Context, tag);
        var position = await SeedHelper.CreatePositionAsync(
            setup.Context, tag, PositionAssignmentType.SinglePerDepartment);
        var employee1 = await SeedHelper.CreateEmployeeAsync(setup.Context, department, null, SeedHelper.NextTag());
        var employee2 = await SeedHelper.CreateEmployeeAsync(setup.Context, department, null, SeedHelper.NextTag());

        await using var actor1 = _environment.CreateActor();
        await using var actor2 = _environment.CreateActor();

        var outcomes = await ConcurrencyGate.RunConcurrently(
            () => actor1.PositionService.AssignEmployeeAsync(position.Id, employee1.Id),
            () => actor2.PositionService.AssignEmployeeAsync(position.Id, employee2.Id));

        ConcurrencyGate.AssertExecutedConcurrently(outcomes[0], outcomes[1]);

        var successes = outcomes.Count(o => o.Value.Success);
        _output.WriteLine(
            $"B1: op1={outcomes[0].Value.Success}:{outcomes[0].Value.Message}; " +
            $"op2={outcomes[1].Value.Success}:{outcomes[1].Value.Message}");

        Assert.Equal(1, successes);

        await using var verify = _environment.CreateActor();
        var occupants = await SeedHelper.OccupantCountAsync(verify.Context, position.Id, department.Id);
        Assert.Equal(1, occupants);
    }

    [Fact]
    public async Task B2_PerDepartment_CrossDepartment_BothSucceed()
    {
        await using var setup = _environment.CreateActor();
        await SeedHelper.EnsureEmployeePermissionGroupAsync(setup.Context);

        var tag = SeedHelper.NextTag();
        var department1 = await SeedHelper.CreateDepartmentAsync(setup.Context, SeedHelper.NextTag());
        var department2 = await SeedHelper.CreateDepartmentAsync(setup.Context, SeedHelper.NextTag());
        var position = await SeedHelper.CreatePositionAsync(
            setup.Context, tag, PositionAssignmentType.SinglePerDepartment);
        var employee1 = await SeedHelper.CreateEmployeeAsync(setup.Context, department1, null, SeedHelper.NextTag());
        var employee2 = await SeedHelper.CreateEmployeeAsync(setup.Context, department2, null, SeedHelper.NextTag());

        await using var actor1 = _environment.CreateActor();
        await using var actor2 = _environment.CreateActor();

        var outcomes = await ConcurrencyGate.RunConcurrently(
            () => actor1.PositionService.AssignEmployeeAsync(position.Id, employee1.Id),
            () => actor2.PositionService.AssignEmployeeAsync(position.Id, employee2.Id));

        ConcurrencyGate.AssertExecutedConcurrently(outcomes[0], outcomes[1]);

        _output.WriteLine(
            $"B2: op1={outcomes[0].Value.Success}:{outcomes[0].Value.Message}; " +
            $"op2={outcomes[1].Value.Success}:{outcomes[1].Value.Message}");

        Assert.All(outcomes, o => Assert.True(o.Value.Success, o.Value.Message));

        await using var verify = _environment.CreateActor();
        Assert.Equal(1, await SeedHelper.OccupantCountAsync(verify.Context, position.Id, department1.Id));
        Assert.Equal(1, await SeedHelper.OccupantCountAsync(verify.Context, position.Id, department2.Id));
    }

    // =========================================================
    // C. Multiple and Opening Limits
    // =========================================================

    [Fact]
    public async Task C1_Multiple_SufficientOpenings_AllThreeHired()
    {
        await using var setup = _environment.CreateActor();
        await SeedHelper.EnsureEmployeePermissionGroupAsync(setup.Context);

        var tag = SeedHelper.NextTag();
        var department = await SeedHelper.CreateDepartmentAsync(setup.Context, tag);
        var position = await SeedHelper.CreatePositionAsync(
            setup.Context, tag, PositionAssignmentType.Multiple);
        var vacancy = await SeedHelper.CreateVacancyAsync(
            setup.Context, department, position, 3, tag);

        var app1 = await SeedHelper.CreateOfferApplicationAsync(setup.Context, vacancy, SeedHelper.NextTag());
        var app2 = await SeedHelper.CreateOfferApplicationAsync(setup.Context, vacancy, SeedHelper.NextTag());
        var app3 = await SeedHelper.CreateOfferApplicationAsync(setup.Context, vacancy, SeedHelper.NextTag());

        await using var actor1 = _environment.CreateActor();
        await using var actor2 = _environment.CreateActor();
        await using var actor3 = _environment.CreateActor();

        var outcomes = await ConcurrencyGate.RunConcurrently(
            () => actor1.HiringService.HireAsync(app1),
            () => actor2.HiringService.HireAsync(app2),
            () => actor3.HiringService.HireAsync(app3));

        foreach (var outcome in outcomes)
        {
            _output.WriteLine(
                $"C1: hire={outcome.Value.Success}:{outcome.Value.Message} ({outcome.ElapsedMs}ms)");
        }

        Assert.All(outcomes, o => Assert.True(o.Value.Success, o.Value.Message));

        await using var verify = _environment.CreateActor();
        var hired = await SeedHelper.HiredCountAsync(verify.Context, vacancy.Id);
        Assert.Equal(3, hired);
    }

    [Fact]
    public async Task C2_Multiple_OneOpening_TwoConcurrentHires_ExactlyOneSucceeds()
    {
        for (var round = 1; round <= 5; round++)
        {
            await using var setup = _environment.CreateActor();
            await SeedHelper.EnsureEmployeePermissionGroupAsync(setup.Context);

            var tag = SeedHelper.NextTag();
            var department = await SeedHelper.CreateDepartmentAsync(setup.Context, tag);
            var position = await SeedHelper.CreatePositionAsync(
                setup.Context, tag, PositionAssignmentType.Multiple);
            var vacancy = await SeedHelper.CreateVacancyAsync(
                setup.Context, department, position, 1, tag);

            var app1 = await SeedHelper.CreateOfferApplicationAsync(setup.Context, vacancy, SeedHelper.NextTag());
            var app2 = await SeedHelper.CreateOfferApplicationAsync(setup.Context, vacancy, SeedHelper.NextTag());

            await using var actor1 = _environment.CreateActor();
            await using var actor2 = _environment.CreateActor();

            var outcomes = await ConcurrencyGate.RunConcurrently(
                () => actor1.HiringService.HireAsync(app1),
                () => actor2.HiringService.HireAsync(app2));

            ConcurrencyGate.AssertExecutedConcurrently(outcomes[0], outcomes[1]);

            var successCount = outcomes.Count(o => o.Value.Success);
            var failure = outcomes.First(o => !o.Value.Success).Value;

            await using var verify = _environment.CreateActor();
            var hired = await SeedHelper.HiredCountAsync(verify.Context, vacancy.Id);

            _output.WriteLine(
                $"C2 round {round}: hire1={outcomes[0].Value.Success}:{outcomes[0].Value.Message} ({outcomes[0].ElapsedMs}ms); " +
                $"hire2={outcomes[1].Value.Success}:{outcomes[1].Value.Message} ({outcomes[1].ElapsedMs}ms); " +
                $"NumberOfOpenings={vacancy.NumberOfOpenings}; finalHiredCount={hired}");

            Assert.Equal(1, successCount);
            Assert.Equal(1, hired);
            Assert.Equal("No available openings remain for this vacancy.", failure.Message);
            Assert.NotEqual("An unexpected error occurred.", failure.Message);
        }

        _output.WriteLine(
            "C2: FIXED — in-lock capacity gate (HiringService.cs, after freshStatus recheck, before user creation) " +
            "serializes on the position lock; exactly one concurrent hire succeeds per round, finalHiredCount=1.");
    }

    [Fact]
    public async Task C3_CapacityBoundary_HireFailsWhileAssignSucceeds()
    {
        await using var setup = _environment.CreateActor();
        await SeedHelper.EnsureEmployeePermissionGroupAsync(setup.Context);

        var tag = SeedHelper.NextTag();
        var department = await SeedHelper.CreateDepartmentAsync(setup.Context, tag);
        var position = await SeedHelper.CreatePositionAsync(
            setup.Context, tag, PositionAssignmentType.Multiple);
        var vacancy = await SeedHelper.CreateVacancyAsync(
            setup.Context, department, position, 1, tag);

        await SeedHelper.CreateHiredApplicationAsync(setup.Context, vacancy, SeedHelper.NextTag());
        var app2 = await SeedHelper.CreateOfferApplicationAsync(setup.Context, vacancy, SeedHelper.NextTag());
        var employee = await SeedHelper.CreateEmployeeAsync(setup.Context, department, null, SeedHelper.NextTag());

        await using var actor1 = _environment.CreateActor();
        await using var actor2 = _environment.CreateActor();

        var outcomes = await ConcurrencyGate.RunConcurrently(
            () => actor1.HiringService.HireAsync(app2),
            () => actor2.PositionService.AssignEmployeeAsync(position.Id, employee.Id));

        ConcurrencyGate.AssertExecutedConcurrently(outcomes[0], outcomes[1]);

        var hireOutcome = outcomes[0].Value;
        var assignOutcome = outcomes[1].Value;

        _output.WriteLine(
            $"C3: hire={hireOutcome.Success}:{hireOutcome.Message}; " +
            $"assign={assignOutcome.Success}:{assignOutcome.Message}");

        Assert.False(hireOutcome.Success);
        Assert.Equal("No available openings remain for this vacancy.", hireOutcome.Message);
        Assert.True(assignOutcome.Success, assignOutcome.Message);

        await using var verify = _environment.CreateActor();
        Assert.Equal(1, await SeedHelper.HiredCountAsync(verify.Context, vacancy.Id));
        Assert.Equal(1, await SeedHelper.OccupantCountAsync(verify.Context, position.Id));
    }

    [Fact]
    public async Task C4_NoRemainingOpenings_SequentialHireFails()
    {
        await using var setup = _environment.CreateActor();
        await SeedHelper.EnsureEmployeePermissionGroupAsync(setup.Context);

        var tag = SeedHelper.NextTag();
        var department = await SeedHelper.CreateDepartmentAsync(setup.Context, tag);
        var position = await SeedHelper.CreatePositionAsync(
            setup.Context, tag, PositionAssignmentType.Multiple);
        var vacancy = await SeedHelper.CreateVacancyAsync(
            setup.Context, department, position, 1, tag);

        await SeedHelper.CreateHiredApplicationAsync(setup.Context, vacancy, SeedHelper.NextTag());
        var app2 = await SeedHelper.CreateOfferApplicationAsync(setup.Context, vacancy, SeedHelper.NextTag());

        await using var actor = _environment.CreateActor();
        var result = await actor.HiringService.HireAsync(app2);

        _output.WriteLine($"C4: hire={result.Success}:{result.Message}");

        Assert.False(result.Success);
        Assert.Equal("No available openings remain for this vacancy.", result.Message);
    }

    // =========================================================
    // D. TransferEmployeeAsync
    // =========================================================

    [Fact]
    public async Task D1_Transfer_ConcurrentAssign_FinalStateConsistent()
    {
        await using var setup = _environment.CreateActor();
        await SeedHelper.EnsureEmployeePermissionGroupAsync(setup.Context);

        var tag = SeedHelper.NextTag();
        var department1 = await SeedHelper.CreateDepartmentAsync(setup.Context, SeedHelper.NextTag());
        var department2 = await SeedHelper.CreateDepartmentAsync(setup.Context, SeedHelper.NextTag());
        var position1 = await SeedHelper.CreatePositionAsync(setup.Context, SeedHelper.NextTag(), PositionAssignmentType.Multiple);
        var position2 = await SeedHelper.CreatePositionAsync(setup.Context, SeedHelper.NextTag(), PositionAssignmentType.Multiple);
        var employee = await SeedHelper.CreateEmployeeAsync(setup.Context, department1, position1, tag);

        await using var actor1 = _environment.CreateActor();
        await using var actor2 = _environment.CreateActor();

        var outcomes = await ConcurrencyGate.RunConcurrently(
            () => actor1.EmployeeService.TransferEmployeeAsync(
                employee.Id, new TransferEmployeeDto { DepartmentId = department2.Id }),
            () => actor2.PositionService.AssignEmployeeAsync(position2.Id, employee.Id));

        _output.WriteLine(
            $"D1: transfer={outcomes[0].Value.Success}:{outcomes[0].Value.Message} ({outcomes[0].ElapsedMs}ms); " +
            $"assign={outcomes[1].Value.Success}:{outcomes[1].Value.Message} ({outcomes[1].ElapsedMs}ms)");

        await using var verify = _environment.CreateActor();
        var fresh = await SeedHelper.FreshEmployeeAsync(verify.Context, employee.Id);

        Assert.NotNull(fresh);
        Assert.True(
            fresh.DepartmentId == department1.Id || fresh.DepartmentId == department2.Id,
            $"Corrupt DepartmentId: {fresh.DepartmentId}");
        Assert.True(
            fresh.PositionId == position1.Id || fresh.PositionId == position2.Id,
            $"Corrupt PositionId: {fresh.PositionId}");

        if (outcomes[0].Value.Success)
        {
            Assert.Equal(department2.Id, fresh.DepartmentId);
        }

        if (outcomes[1].Value.Success)
        {
            Assert.Equal(position2.Id, fresh.PositionId);
        }
    }

    [Fact]
    public async Task D2_Transfer_NullPositionId_ConcurrentAssign_FinalStateConsistent()
    {
        await using var setup = _environment.CreateActor();
        await SeedHelper.EnsureEmployeePermissionGroupAsync(setup.Context);

        var department1 = await SeedHelper.CreateDepartmentAsync(setup.Context, SeedHelper.NextTag());
        var department2 = await SeedHelper.CreateDepartmentAsync(setup.Context, SeedHelper.NextTag());
        var position = await SeedHelper.CreatePositionAsync(setup.Context, SeedHelper.NextTag(), PositionAssignmentType.Multiple);
        var employee = await SeedHelper.CreateEmployeeAsync(setup.Context, department1, null, SeedHelper.NextTag());

        await using var actor1 = _environment.CreateActor();
        await using var actor2 = _environment.CreateActor();

        var outcomes = await ConcurrencyGate.RunConcurrently(
            () => actor1.EmployeeService.TransferEmployeeAsync(
                employee.Id, new TransferEmployeeDto { DepartmentId = department2.Id }),
            () => actor2.PositionService.AssignEmployeeAsync(position.Id, employee.Id));

        _output.WriteLine(
            $"D2: transfer={outcomes[0].Value.Success}:{outcomes[0].Value.Message} ({outcomes[0].ElapsedMs}ms); " +
            $"assign={outcomes[1].Value.Success}:{outcomes[1].Value.Message} ({outcomes[1].ElapsedMs}ms)");

        await using var verify = _environment.CreateActor();
        var fresh = await SeedHelper.FreshEmployeeAsync(verify.Context, employee.Id);

        Assert.NotNull(fresh);
        Assert.True(
            fresh.DepartmentId == department1.Id || fresh.DepartmentId == department2.Id,
            $"Corrupt DepartmentId: {fresh.DepartmentId}");
        Assert.True(
            fresh.PositionId == null || fresh.PositionId == position.Id,
            $"Corrupt PositionId: {fresh.PositionId}");

        if (outcomes[0].Value.Success)
        {
            Assert.Equal(department2.Id, fresh.DepartmentId);
        }

        if (outcomes[1].Value.Success)
        {
            Assert.Equal(position.Id, fresh.PositionId);
        }
    }

    // =========================================================
    // E. Position Policy Updates
    // =========================================================

    [Fact]
    public async Task E1_PolicyTighten_UnderConcurrentAssign_InvariantsHold()
    {
        await using var setup = _environment.CreateActor();
        await SeedHelper.EnsureEmployeePermissionGroupAsync(setup.Context);

        var tag = SeedHelper.NextTag();
        var department = await SeedHelper.CreateDepartmentAsync(setup.Context, tag);
        var position = await SeedHelper.CreatePositionAsync(
            setup.Context, tag, PositionAssignmentType.SinglePerDepartment);
        var employee = await SeedHelper.CreateEmployeeAsync(setup.Context, department, null, SeedHelper.NextTag());

        await using var actor1 = _environment.CreateActor();
        await using var actor2 = _environment.CreateActor();

        var outcomes = await ConcurrencyGate.RunConcurrently(
            () => actor1.PositionService.UpdateAsync(
                position.Id,
                new UpdatePositionDto { AssignmentType = PositionAssignmentType.SingleCompanyWide }),
            () => actor2.PositionService.AssignEmployeeAsync(position.Id, employee.Id));

        ConcurrencyGate.AssertExecutedConcurrently(outcomes[0], outcomes[1]);

        _output.WriteLine(
            $"E1: update={outcomes[0].Value.Success}:{outcomes[0].Value.Message} ({outcomes[0].ElapsedMs}ms); " +
            $"assign={outcomes[1].Value.Success}:{outcomes[1].Value.Message} ({outcomes[1].ElapsedMs}ms)");

        Assert.All(outcomes, o => Assert.True(o.Value.Success, o.Value.Message));

        await using var verify = _environment.CreateActor();
        var freshPosition = await SeedHelper.FreshPositionAsync(verify.Context, position.Id);
        Assert.NotNull(freshPosition);
        Assert.Equal(PositionAssignmentType.SingleCompanyWide, freshPosition.AssignmentType);
        Assert.Equal(1, await SeedHelper.OccupantCountAsync(verify.Context, position.Id));
    }

    [Fact]
    public async Task E2_PolicyTighten_WithTwoOccupants_Rejected()
    {
        await using var setup = _environment.CreateActor();
        await SeedHelper.EnsureEmployeePermissionGroupAsync(setup.Context);

        var tag = SeedHelper.NextTag();
        var department1 = await SeedHelper.CreateDepartmentAsync(setup.Context, SeedHelper.NextTag());
        var department2 = await SeedHelper.CreateDepartmentAsync(setup.Context, SeedHelper.NextTag());
        var position = await SeedHelper.CreatePositionAsync(
            setup.Context, tag, PositionAssignmentType.SinglePerDepartment);

        var employee1 = await SeedHelper.CreateEmployeeAsync(setup.Context, department1, null, SeedHelper.NextTag());
        var employee2 = await SeedHelper.CreateEmployeeAsync(setup.Context, department2, null, SeedHelper.NextTag());

        await using var actor = _environment.CreateActor();

        var assign1 = await actor.PositionService.AssignEmployeeAsync(position.Id, employee1.Id);
        var assign2 = await actor.PositionService.AssignEmployeeAsync(position.Id, employee2.Id);
        Assert.True(assign1.Success, assign1.Message);
        Assert.True(assign2.Success, assign2.Message);

        var update = await actor.PositionService.UpdateAsync(
            position.Id,
            new UpdatePositionDto { AssignmentType = PositionAssignmentType.SingleCompanyWide });

        _output.WriteLine($"E2: update={update.Success}:{update.Message}");

        Assert.False(update.Success);
        Assert.Contains("Cannot change to SingleCompanyWide", update.Message);

        await using var verify = _environment.CreateActor();
        var freshPosition = await SeedHelper.FreshPositionAsync(verify.Context, position.Id);
        Assert.NotNull(freshPosition);
        Assert.Equal(PositionAssignmentType.SinglePerDepartment, freshPosition.AssignmentType);
        Assert.Equal(2, await SeedHelper.OccupantCountAsync(verify.Context, position.Id));
    }

    // =========================================================
    // F. Position Deletion
    // =========================================================

    [Fact]
    public async Task F1_DeleteVsAssign_ExactlyOneSucceeds()
    {
        await using var setup = _environment.CreateActor();
        await SeedHelper.EnsureEmployeePermissionGroupAsync(setup.Context);

        var tag = SeedHelper.NextTag();
        var department = await SeedHelper.CreateDepartmentAsync(setup.Context, tag);
        var position = await SeedHelper.CreatePositionAsync(
            setup.Context, tag, PositionAssignmentType.Multiple);
        var employee = await SeedHelper.CreateEmployeeAsync(setup.Context, department, null, SeedHelper.NextTag());

        await using var actor1 = _environment.CreateActor();
        await using var actor2 = _environment.CreateActor();

        var outcomes = await ConcurrencyGate.RunConcurrently(
            () => actor1.PositionService.DeleteAsync(position.Id),
            () => actor2.PositionService.AssignEmployeeAsync(position.Id, employee.Id));

        ConcurrencyGate.AssertExecutedConcurrently(outcomes[0], outcomes[1]);

        var deleteOutcome = outcomes[0].Value;
        var assignOutcome = outcomes[1].Value;

        _output.WriteLine(
            $"F1: delete={deleteOutcome.Success}:{deleteOutcome.Message}; " +
            $"assign={assignOutcome.Success}:{assignOutcome.Message}");

        Assert.True(deleteOutcome.Success ^ assignOutcome.Success,
            $"Expected exactly one success, got delete={deleteOutcome.Success}, assign={assignOutcome.Success}");

        await using var verify = _environment.CreateActor();

        if (deleteOutcome.Success)
        {
            Assert.False(assignOutcome.Success);
            Assert.Equal("Position not found.", assignOutcome.Message);

            var deleted = await verify.Context.Positions
                .IgnoreQueryFilters()
                .AsNoTracking()
                .FirstAsync(x => x.Id == position.Id);
            Assert.True(deleted.IsDeleted);
            Assert.Equal(0, await SeedHelper.OccupantCountAsync(verify.Context, position.Id));
        }
        else
        {
            Assert.True(assignOutcome.Success, assignOutcome.Message);
            Assert.Equal("Cannot delete a position assigned to employees.", deleteOutcome.Message);

            var alive = await SeedHelper.FreshPositionAsync(verify.Context, position.Id);
            Assert.NotNull(alive);
            Assert.False(alive.IsDeleted);
            Assert.Equal(1, await SeedHelper.OccupantCountAsync(verify.Context, position.Id));
        }
    }

    [Fact]
    public async Task F2_DeleteVsHire_ExactlyOneSucceeds()
    {
        await using var setup = _environment.CreateActor();
        await SeedHelper.EnsureEmployeePermissionGroupAsync(setup.Context);

        var tag = SeedHelper.NextTag();
        var department = await SeedHelper.CreateDepartmentAsync(setup.Context, tag);
        var position = await SeedHelper.CreatePositionAsync(
            setup.Context, tag, PositionAssignmentType.Multiple);
        var vacancy = await SeedHelper.CreateVacancyAsync(
            setup.Context, department, position, 5, tag);
        var application = await SeedHelper.CreateOfferApplicationAsync(setup.Context, vacancy, SeedHelper.NextTag());

        await using var actor1 = _environment.CreateActor();
        await using var actor2 = _environment.CreateActor();

        var outcomes = await ConcurrencyGate.RunConcurrently(
            () => actor1.PositionService.DeleteAsync(position.Id),
            () => actor2.HiringService.HireAsync(application));

        ConcurrencyGate.AssertExecutedConcurrently(outcomes[0], outcomes[1]);

        var deleteOutcome = outcomes[0].Value;
        var hireOutcome = outcomes[1].Value;

        _output.WriteLine(
            $"F2: delete={deleteOutcome.Success}:{deleteOutcome.Message}; " +
            $"hire={hireOutcome.Success}:{hireOutcome.Message}");

        Assert.True(deleteOutcome.Success ^ hireOutcome.Success,
            $"Expected exactly one success, got delete={deleteOutcome.Success}, hire={hireOutcome.Success}");

        await using var verify = _environment.CreateActor();

        if (deleteOutcome.Success)
        {
            Assert.False(hireOutcome.Success);
            Assert.Equal("Position not found.", hireOutcome.Message);

            var deleted = await verify.Context.Positions
                .IgnoreQueryFilters()
                .AsNoTracking()
                .FirstAsync(x => x.Id == position.Id);
            Assert.True(deleted.IsDeleted);
        }
        else
        {
            Assert.True(hireOutcome.Success, hireOutcome.Message);
            Assert.Equal("Cannot delete a position assigned to employees.", deleteOutcome.Message);
            Assert.Equal(1, await SeedHelper.HiredCountAsync(verify.Context, vacancy.Id));
        }
    }

    // =========================================================
    // G. Regression
    // =========================================================

    [Fact]
    public async Task G1_Multiple_TwoSameDepartmentAssigns_BothSucceed()
    {
        await using var setup = _environment.CreateActor();
        await SeedHelper.EnsureEmployeePermissionGroupAsync(setup.Context);

        var tag = SeedHelper.NextTag();
        var department = await SeedHelper.CreateDepartmentAsync(setup.Context, tag);
        var position = await SeedHelper.CreatePositionAsync(
            setup.Context, tag, PositionAssignmentType.Multiple);
        var employee1 = await SeedHelper.CreateEmployeeAsync(setup.Context, department, null, SeedHelper.NextTag());
        var employee2 = await SeedHelper.CreateEmployeeAsync(setup.Context, department, null, SeedHelper.NextTag());

        await using var actor = _environment.CreateActor();

        var result1 = await actor.PositionService.AssignEmployeeAsync(position.Id, employee1.Id);
        var result2 = await actor.PositionService.AssignEmployeeAsync(position.Id, employee2.Id);

        Assert.True(result1.Success, result1.Message);
        Assert.True(result2.Success, result2.Message);

        await using var verify = _environment.CreateActor();
        Assert.Equal(2, await SeedHelper.OccupantCountAsync(verify.Context, position.Id));
    }

    [Fact]
    public async Task G2_CompanyWide_SecondAssign_Rejected()
    {
        await using var setup = _environment.CreateActor();
        await SeedHelper.EnsureEmployeePermissionGroupAsync(setup.Context);

        var department1 = await SeedHelper.CreateDepartmentAsync(setup.Context, SeedHelper.NextTag());
        var department2 = await SeedHelper.CreateDepartmentAsync(setup.Context, SeedHelper.NextTag());
        var position = await SeedHelper.CreatePositionAsync(
            setup.Context, SeedHelper.NextTag(), PositionAssignmentType.SingleCompanyWide);
        var employee1 = await SeedHelper.CreateEmployeeAsync(setup.Context, department1, null, SeedHelper.NextTag());
        var employee2 = await SeedHelper.CreateEmployeeAsync(setup.Context, department2, null, SeedHelper.NextTag());

        await using var actor = _environment.CreateActor();

        var first = await actor.PositionService.AssignEmployeeAsync(position.Id, employee1.Id);
        var second = await actor.PositionService.AssignEmployeeAsync(position.Id, employee2.Id);

        Assert.True(first.Success, first.Message);
        Assert.False(second.Success);
        Assert.Equal("This position is already assigned to another employee.", second.Message);
    }

    [Fact]
    public async Task G3_PerDepartment_CrossDeptAllowed_SameDeptRejected()
    {
        await using var setup = _environment.CreateActor();
        await SeedHelper.EnsureEmployeePermissionGroupAsync(setup.Context);

        var department1 = await SeedHelper.CreateDepartmentAsync(setup.Context, SeedHelper.NextTag());
        var department2 = await SeedHelper.CreateDepartmentAsync(setup.Context, SeedHelper.NextTag());
        var position = await SeedHelper.CreatePositionAsync(
            setup.Context, SeedHelper.NextTag(), PositionAssignmentType.SinglePerDepartment);
        var employee1 = await SeedHelper.CreateEmployeeAsync(setup.Context, department1, null, SeedHelper.NextTag());
        var employee2 = await SeedHelper.CreateEmployeeAsync(setup.Context, department1, null, SeedHelper.NextTag());
        var employee3 = await SeedHelper.CreateEmployeeAsync(setup.Context, department2, null, SeedHelper.NextTag());

        await using var actor = _environment.CreateActor();

        var first = await actor.PositionService.AssignEmployeeAsync(position.Id, employee1.Id);
        var sameDept = await actor.PositionService.AssignEmployeeAsync(position.Id, employee2.Id);
        var crossDept = await actor.PositionService.AssignEmployeeAsync(position.Id, employee3.Id);

        Assert.True(first.Success, first.Message);
        Assert.False(sameDept.Success);
        Assert.Equal(
            "This position is already assigned to another employee in the same department.",
            sameDept.Message);
        Assert.True(crossDept.Success, crossDept.Message);
    }

    [Fact]
    public async Task G4_SoftDeletedPosition_AssignFails_PositionNotFound()
    {
        await using var setup = _environment.CreateActor();
        await SeedHelper.EnsureEmployeePermissionGroupAsync(setup.Context);

        var department = await SeedHelper.CreateDepartmentAsync(setup.Context, SeedHelper.NextTag());
        var position = await SeedHelper.CreatePositionAsync(
            setup.Context, SeedHelper.NextTag(), PositionAssignmentType.Multiple);
        var employee = await SeedHelper.CreateEmployeeAsync(setup.Context, department, null, SeedHelper.NextTag());

        await using var actor = _environment.CreateActor();

        var delete = await actor.PositionService.DeleteAsync(position.Id);
        Assert.True(delete.Success, delete.Message);

        var assign = await actor.PositionService.AssignEmployeeAsync(position.Id, employee.Id);
        Assert.False(assign.Success);
        Assert.Equal("Position not found.", assign.Message);
    }

    [Fact]
    public async Task G5_SoftDeletedEmployee_DoesNotBlockCompanyWide()
    {
        await using var setup = _environment.CreateActor();
        await SeedHelper.EnsureEmployeePermissionGroupAsync(setup.Context);

        var department = await SeedHelper.CreateDepartmentAsync(setup.Context, SeedHelper.NextTag());
        var position = await SeedHelper.CreatePositionAsync(
            setup.Context, SeedHelper.NextTag(), PositionAssignmentType.SingleCompanyWide);
        var employee1 = await SeedHelper.CreateEmployeeAsync(setup.Context, department, null, SeedHelper.NextTag());
        var employee2 = await SeedHelper.CreateEmployeeAsync(setup.Context, department, null, SeedHelper.NextTag());

        await using var actor = _environment.CreateActor();

        var first = await actor.PositionService.AssignEmployeeAsync(position.Id, employee1.Id);
        Assert.True(first.Success, first.Message);

        await SeedHelper.SoftDeleteEmployeeAsync(setup.Context, employee1.Id);

        var second = await actor.PositionService.AssignEmployeeAsync(position.Id, employee2.Id);
        Assert.True(second.Success, second.Message);

        await using var verify = _environment.CreateActor();
        Assert.Equal(1, await SeedHelper.OccupantCountAsync(verify.Context, position.Id));
    }

    [Fact]
    public async Task G6_Transfer_Sequential_SucceedsAndUpdatesDepartment()
    {
        await using var setup = _environment.CreateActor();
        await SeedHelper.EnsureEmployeePermissionGroupAsync(setup.Context);

        var department1 = await SeedHelper.CreateDepartmentAsync(setup.Context, SeedHelper.NextTag());
        var department2 = await SeedHelper.CreateDepartmentAsync(setup.Context, SeedHelper.NextTag());
        var position = await SeedHelper.CreatePositionAsync(
            setup.Context, SeedHelper.NextTag(), PositionAssignmentType.Multiple);
        var employee = await SeedHelper.CreateEmployeeAsync(setup.Context, department1, position, SeedHelper.NextTag());

        await using var actor = _environment.CreateActor();

        var transfer = await actor.EmployeeService.TransferEmployeeAsync(
            employee.Id, new TransferEmployeeDto { DepartmentId = department2.Id });

        Assert.True(transfer.Success, transfer.Message);

        await using var verify = _environment.CreateActor();
        var fresh = await SeedHelper.FreshEmployeeAsync(verify.Context, employee.Id);
        Assert.NotNull(fresh);
        Assert.Equal(department2.Id, fresh.DepartmentId);
        Assert.Equal(position.Id, fresh.PositionId);
    }
}
