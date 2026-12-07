using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MicroERP.Domin.Enums;
using Xunit;
using Xunit.Abstractions;

namespace MicroERP.ConcurrencyTests;

[Collection("SqlServerTests")]
public sealed class TriggerMatrixTests : IClassFixture<TestEnvironment>
{
    private readonly TestEnvironment _environment;

    private readonly ITestOutputHelper _output;

    public TriggerMatrixTests(
        TestEnvironment environment,
        ITestOutputHelper output)
    {
        _environment = environment;
        _output = output;
    }

    private sealed record RawOutcome(bool Success, int ErrorNumber, string? Message, int RowsAffected);

    private static async Task<RawOutcome> TryRawAsync(
        string sql,
        params (string Name, object Value)[] parameters)
    {
        try
        {
            await using var connection =
                new SqlConnection(TestEnvironment.ConnectionString);
            await connection.OpenAsync();

            await using var command = new SqlCommand(sql, connection);
            foreach (var (name, value) in parameters)
            {
                command.Parameters.AddWithValue(name, value);
            }

            var rows = await command.ExecuteNonQueryAsync();
            return new RawOutcome(true, 0, null, rows);
        }
        catch (SqlException ex)
        {
            return new RawOutcome(false, ex.Number, ex.Message, 0);
        }
    }

    private static async Task<int> ScalarIntAsync(
        string sql,
        params (string Name, object Value)[] parameters)
    {
        await using var connection =
            new SqlConnection(TestEnvironment.ConnectionString);
        await connection.OpenAsync();

        await using var command = new SqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        var result = await command.ExecuteScalarAsync();
        return Convert.ToInt32(result);
    }

    private const string HireSql =
        "UPDATE JobApplications SET Status = 5 WHERE Id = @id";

    private async Task<(MicroERP.Domin.Entities.Employees.Department Department,
        MicroERP.Domin.Entities.Employees.Position Position,
        MicroERP.Domin.Entities.Recruitment.JobVacancy Vacancy)> SeedVacancyAsync(
        MicroERP.Persistence.ApplicationDbContext context,
        int numberOfOpenings)
    {
        var tag = SeedHelper.NextTag();
        var department = await SeedHelper.CreateDepartmentAsync(context, tag);
        var position = await SeedHelper.CreatePositionAsync(
            context, tag, PositionAssignmentType.Multiple);
        var vacancy = await SeedHelper.CreateVacancyAsync(
            context, department, position, numberOfOpenings, tag);
        return (department, position, vacancy);
    }

    // =========================================================
    // T1. Non-cooperative raw SQL capacity violation
    // =========================================================

    [Fact]
    public async Task T1_RawSql_HireBeyondCapacity_Rejected()
    {
        await using var setup = _environment.CreateActor();
        var (_, _, vacancy) = await SeedVacancyAsync(setup.Context, 1);

        await SeedHelper.CreateHiredApplicationAsync(
            setup.Context, vacancy, SeedHelper.NextTag());
        var offerApp = await SeedHelper.CreateOfferApplicationAsync(
            setup.Context, vacancy, SeedHelper.NextTag());

        var outcome = await TryRawAsync(
            HireSql,
            ("@id", offerApp));

        _output.WriteLine(
            $"T1: success={outcome.Success}; error={outcome.ErrorNumber}; " +
            $"rows={outcome.RowsAffected}");

        Assert.False(outcome.Success);
        Assert.Equal(50001, outcome.ErrorNumber);

        await using var verify = _environment.CreateActor();
        Assert.Equal(
            (int)ApplicationStatus.Offer,
            await ScalarIntAsync(
                "SELECT Status FROM JobApplications WHERE Id = @id",
                ("@id", offerApp)));
        Assert.Equal(
            1,
            await SeedHelper.HiredCountAsync(verify.Context, vacancy.Id));
    }

    // =========================================================
    // T2. Concurrent raw SQL Hired writes (bypass C2 gate)
    // =========================================================

    [Fact]
    public async Task T2_ConcurrentRawSqlHires_ExactlyOneSucceeds()
    {
        await using var setup = _environment.CreateActor();
        var (_, _, vacancy) = await SeedVacancyAsync(setup.Context, 1);

        var app1 = await SeedHelper.CreateOfferApplicationAsync(
            setup.Context, vacancy, SeedHelper.NextTag());
        var app2 = await SeedHelper.CreateOfferApplicationAsync(
            setup.Context, vacancy, SeedHelper.NextTag());

        var outcomes = await ConcurrencyGate.RunConcurrently(
            () => TryRawAsync(HireSql, ("@id", app1)),
            () => TryRawAsync(HireSql, ("@id", app2)));

        _output.WriteLine(
            $"T2: op1 success={outcomes[0].Value.Success} err={outcomes[0].Value.ErrorNumber} ({outcomes[0].ElapsedMs}ms); " +
            $"op2 success={outcomes[1].Value.Success} err={outcomes[1].Value.ErrorNumber} ({outcomes[1].ElapsedMs}ms)");

        var successes = outcomes.Count(o => o.Value.Success);
        Assert.Equal(1, successes);

        var failure = outcomes.First(o => !o.Value.Success).Value;
        Assert.Equal(50001, failure.ErrorNumber);

        await using var verify = _environment.CreateActor();
        Assert.Equal(
            1,
            await SeedHelper.HiredCountAsync(verify.Context, vacancy.Id));
    }

    // =========================================================
    // T3. Multi-row over-capacity UPDATE fails atomically
    // =========================================================

    [Fact]
    public async Task T3_MultiRowHireOverCapacity_AllReverted()
    {
        await using var setup = _environment.CreateActor();
        var (_, _, vacancy) = await SeedVacancyAsync(setup.Context, 1);

        var app1 = await SeedHelper.CreateOfferApplicationAsync(
            setup.Context, vacancy, SeedHelper.NextTag());
        var app2 = await SeedHelper.CreateOfferApplicationAsync(
            setup.Context, vacancy, SeedHelper.NextTag());
        var app3 = await SeedHelper.CreateOfferApplicationAsync(
            setup.Context, vacancy, SeedHelper.NextTag());

        var outcome = await TryRawAsync(
            "UPDATE JobApplications SET Status = 5 " +
            "WHERE Id IN (@a, @b, @c)",
            ("@a", app1), ("@b", app2), ("@c", app3));

        _output.WriteLine(
            $"T3: success={outcome.Success}; error={outcome.ErrorNumber}; rows={outcome.RowsAffected}");

        Assert.False(outcome.Success);
        Assert.Equal(50001, outcome.ErrorNumber);

        await using var verify = _environment.CreateActor();
        Assert.Equal(
            0,
            await SeedHelper.HiredCountAsync(verify.Context, vacancy.Id));

        var offerCount = await ScalarIntAsync(
            "SELECT COUNT(*) FROM JobApplications " +
            "WHERE JobVacancyId = @vid AND Status = 4 AND IsDeleted = 0",
            ("@vid", vacancy.Id));
        Assert.Equal(3, offerCount);
    }

    // =========================================================
    // T4. Multi-row UPDATE across two valid vacancies succeeds
    // =========================================================

    [Fact]
    public async Task T4_MultiRowHireAcrossVacancies_BothSucceed()
    {
        await using var setup = _environment.CreateActor();
        var (_, _, vacancy1) = await SeedVacancyAsync(setup.Context, 1);
        var (_, _, vacancy2) = await SeedVacancyAsync(setup.Context, 1);

        var app1 = await SeedHelper.CreateOfferApplicationAsync(
            setup.Context, vacancy1, SeedHelper.NextTag());
        var app2 = await SeedHelper.CreateOfferApplicationAsync(
            setup.Context, vacancy2, SeedHelper.NextTag());

        var outcome = await TryRawAsync(
            "UPDATE JobApplications SET Status = 5 WHERE Id IN (@a, @b)",
            ("@a", app1), ("@b", app2));

        _output.WriteLine(
            $"T4: success={outcome.Success}; rows={outcome.RowsAffected}");

        Assert.True(outcome.Success, outcome.Message);
        Assert.Equal(2, outcome.RowsAffected);

        await using var verify = _environment.CreateActor();
        Assert.Equal(1, await SeedHelper.HiredCountAsync(verify.Context, vacancy1.Id));
        Assert.Equal(1, await SeedHelper.HiredCountAsync(verify.Context, vacancy2.Id));
    }

    // =========================================================
    // T5. Hired application transfer (valid and invalid)
    // =========================================================

    [Fact]
    public async Task T5_HiredTransfer_ValidSucceeds_IntoFullFails()
    {
        await using var setup = _environment.CreateActor();
        var (_, _, sourceA) = await SeedVacancyAsync(setup.Context, 1);
        var (_, _, destB) = await SeedVacancyAsync(setup.Context, 2);
        var (_, _, sourceC) = await SeedVacancyAsync(setup.Context, 1);
        var (_, _, destD) = await SeedVacancyAsync(setup.Context, 1);

        var hiredA = await SeedHelper.CreateHiredApplicationAsync(
            setup.Context, sourceA, SeedHelper.NextTag());
        var hiredC = await SeedHelper.CreateHiredApplicationAsync(
            setup.Context, sourceC, SeedHelper.NextTag());
        await SeedHelper.CreateHiredApplicationAsync(
            setup.Context, destD, SeedHelper.NextTag());

        var valid = await TryRawAsync(
            "UPDATE JobApplications SET JobVacancyId = @dest WHERE Id = @id",
            ("@dest", destB.Id), ("@id", hiredA));

        _output.WriteLine(
            $"T5a (transfer into open vacancy): success={valid.Success}; error={valid.ErrorNumber}");

        Assert.True(valid.Success, valid.Message);

        var invalid = await TryRawAsync(
            "UPDATE JobApplications SET JobVacancyId = @dest WHERE Id = @id",
            ("@dest", destD.Id), ("@id", hiredC));

        _output.WriteLine(
            $"T5b (transfer into full vacancy): success={invalid.Success}; error={invalid.ErrorNumber}");

        Assert.False(invalid.Success);
        Assert.Equal(50001, invalid.ErrorNumber);

        await using var verify = _environment.CreateActor();
        Assert.Equal(0, await SeedHelper.HiredCountAsync(verify.Context, sourceA.Id));
        Assert.Equal(1, await SeedHelper.HiredCountAsync(verify.Context, destB.Id));
        Assert.Equal(1, await SeedHelper.HiredCountAsync(verify.Context, sourceC.Id));
        Assert.Equal(1, await SeedHelper.HiredCountAsync(verify.Context, destD.Id));

        Assert.Equal(
            destB.Id,
            await ScalarIntAsync(
                "SELECT JobVacancyId FROM JobApplications WHERE Id = @id",
                ("@id", hiredA)));
        Assert.Equal(
            sourceC.Id,
            await ScalarIntAsync(
                "SELECT JobVacancyId FROM JobApplications WHERE Id = @id",
                ("@id", hiredC)));
    }

    // =========================================================
    // T6. Hired status reversal frees capacity
    // =========================================================

    [Fact]
    public async Task T6_HiredReversal_SucceedsAndFreesCapacity()
    {
        await using var setup = _environment.CreateActor();
        var (_, _, vacancy) = await SeedVacancyAsync(setup.Context, 2);

        var hired = await SeedHelper.CreateHiredApplicationAsync(
            setup.Context, vacancy, SeedHelper.NextTag());

        var outcome = await TryRawAsync(
            "UPDATE JobApplications SET Status = 6 WHERE Id = @id",
            ("@id", hired));

        _output.WriteLine($"T6: success={outcome.Success}; error={outcome.ErrorNumber}");

        Assert.True(outcome.Success, outcome.Message);

        await using var verify = _environment.CreateActor();
        Assert.Equal(
            0,
            await SeedHelper.HiredCountAsync(verify.Context, vacancy.Id));
    }

    // =========================================================
    // T9. Atomic rollback of invalid hire + sentinel write
    // =========================================================

    [Fact]
    public async Task T9_InvalidHireInsideTransaction_RollsBackAtomically()
    {
        await using var setup = _environment.CreateActor();
        var (_, _, vacancy) = await SeedVacancyAsync(setup.Context, 1);

        await SeedHelper.CreateHiredApplicationAsync(
            setup.Context, vacancy, SeedHelper.NextTag());
        var offerApp = await SeedHelper.CreateOfferApplicationAsync(
            setup.Context, vacancy, SeedHelper.NextTag());

        var sentinelCode = $"sent{SeedHelper.NextTag()}";
        int errorNumber;

        await using (var connection =
            new SqlConnection(TestEnvironment.ConnectionString))
        {
            await connection.OpenAsync();

            await using var transaction =
                (SqlTransaction)await connection.BeginTransactionAsync();

            try
            {
                await using (var sentinel = new SqlCommand(
                    "INSERT INTO Departments " +
                    "(Code, NameAr, NameEn, HasManager, CreatedOn, IsActive, IsDeleted) " +
                    "VALUES (@code, @ar, @en, 0, SYSUTCDATETIME(), 1, 0)",
                    connection, transaction))
                {
                    sentinel.Parameters.AddWithValue("@code", sentinelCode);
                    sentinel.Parameters.AddWithValue("@ar", sentinelCode);
                    sentinel.Parameters.AddWithValue("@en", sentinelCode);
                    await sentinel.ExecuteNonQueryAsync();
                }

                await using (var hire = new SqlCommand(
                    "UPDATE JobApplications SET Status = 5 WHERE Id = @id",
                    connection, transaction))
                {
                    hire.Parameters.AddWithValue("@id", offerApp);
                    await hire.ExecuteNonQueryAsync();
                }

                errorNumber = 0;
            }
            catch (SqlException ex)
            {
                errorNumber = ex.Number;
            }

            if (transaction.Connection is not null)
            {
                await transaction.RollbackAsync();
            }
        }

        _output.WriteLine($"T9: trigger error number observed = {errorNumber}");

        Assert.Equal(50001, errorNumber);

        var sentinelExists = await ScalarIntAsync(
            "SELECT COUNT(*) FROM Departments WHERE Code = @code",
            ("@code", sentinelCode));
        Assert.Equal(0, sentinelExists);

        Assert.Equal(
            (int)ApplicationStatus.Offer,
            await ScalarIntAsync(
                "SELECT Status FROM JobApplications WHERE Id = @id",
                ("@id", offerApp)));

        await using var verify = _environment.CreateActor();
        Assert.Equal(
            1,
            await SeedHelper.HiredCountAsync(verify.Context, vacancy.Id));
    }

    // =========================================================
    // T10. Pre-existing over-capacity data behavior
    // =========================================================

    [Fact]
    public async Task T10_PreExistingViolation_UnrelatedWritesAllowed_HiredWritesRejected()
    {
        await using var setup = _environment.CreateActor();

        var tag = SeedHelper.NextTag();
        var department = await SeedHelper.CreateDepartmentAsync(setup.Context, tag);
        var position = await SeedHelper.CreatePositionAsync(
            setup.Context, tag, PositionAssignmentType.Multiple);
        var violated = await SeedHelper.CreateVacancyAsync(
            setup.Context, department, position, 1, tag);
        var unrelated = await SeedHelper.CreateVacancyAsync(
            setup.Context, department, position, 1, SeedHelper.NextTag());

        try
        {
            await TryRawAsync(
                "DROP TRIGGER IF EXISTS [dbo].[TR_TRG_JobApplications_HiringCapacity]");

            await SeedHelper.CreateHiredApplicationAsync(
                setup.Context, violated, SeedHelper.NextTag());
            await SeedHelper.CreateHiredApplicationAsync(
                setup.Context, violated, SeedHelper.NextTag());

            var unrelatedOffer = await SeedHelper.CreateOfferApplicationAsync(
                setup.Context, unrelated, SeedHelper.NextTag());
            var worsenOffer = await SeedHelper.CreateOfferApplicationAsync(
                setup.Context, violated, SeedHelper.NextTag());

            var recreate = await TryRawAsync(
                MicroERP.Persistence.Migrations
                    .AddHiringCapacityTriggers.HiringCapacityTriggerSql);
            Assert.True(recreate.Success, recreate.Message);

            var unrelatedUpdate = await TryRawAsync(
                "UPDATE JobApplications SET ScreeningNotes = @notes WHERE Id = @id",
                ("@notes", "unrelated-ok"), ("@id", unrelatedOffer));

            _output.WriteLine(
                $"T10a (unrelated update on clean vacancy): success={unrelatedUpdate.Success}");

            Assert.True(unrelatedUpdate.Success, unrelatedUpdate.Message);

            var worsen = await TryRawAsync(
                HireSql,
                ("@id", worsenOffer));

            _output.WriteLine(
                $"T10b (new hire on violated vacancy): success={worsen.Success}; error={worsen.ErrorNumber}");

            Assert.False(worsen.Success);
            Assert.Equal(50001, worsen.ErrorNumber);

            await using var verify = _environment.CreateActor();
            Assert.Equal(
                2,
                await SeedHelper.HiredCountAsync(verify.Context, violated.Id));
            Assert.Equal(
                (int)ApplicationStatus.Offer,
                await ScalarIntAsync(
                    "SELECT Status FROM JobApplications WHERE Id = @id",
                    ("@id", worsenOffer)));
        }
        finally
        {
            var restore = await TryRawAsync(
                MicroERP.Persistence.Migrations
                    .AddHiringCapacityTriggers.HiringCapacityTriggerSql);
            Assert.True(restore.Success, restore.Message);
        }
    }

    // =========================================================
    // T11. Openings-reduction guard
    // =========================================================

    [Fact]
    public async Task T11_OpeningsReduction_BelowHiredRejected_ValidAccepted()
    {
        await using var setup = _environment.CreateActor();
        var (_, _, vacancy) = await SeedVacancyAsync(setup.Context, 3);

        await SeedHelper.CreateHiredApplicationAsync(
            setup.Context, vacancy, SeedHelper.NextTag());
        await SeedHelper.CreateHiredApplicationAsync(
            setup.Context, vacancy, SeedHelper.NextTag());

        var below = await TryRawAsync(
            "UPDATE JobVacancies SET NumberOfOpenings = @n WHERE Id = @id",
            ("@n", 1), ("@id", vacancy.Id));

        _output.WriteLine(
            $"T11a (reduce 3→1 with 2 hired): success={below.Success}; error={below.ErrorNumber}");

        Assert.False(below.Success);
        Assert.Equal(50002, below.ErrorNumber);
        Assert.Equal(
            3,
            await ScalarIntAsync(
                "SELECT NumberOfOpenings FROM JobVacancies WHERE Id = @id",
                ("@id", vacancy.Id)));

        var exact = await TryRawAsync(
            "UPDATE JobVacancies SET NumberOfOpenings = @n WHERE Id = @id",
            ("@n", 2), ("@id", vacancy.Id));

        _output.WriteLine(
            $"T11b (reduce 3→2 with 2 hired): success={exact.Success}; error={exact.ErrorNumber}");

        Assert.True(exact.Success, exact.Message);
        Assert.Equal(
            2,
            await ScalarIntAsync(
                "SELECT NumberOfOpenings FROM JobVacancies WHERE Id = @id",
                ("@id", vacancy.Id)));

        var increase = await TryRawAsync(
            "UPDATE JobVacancies SET NumberOfOpenings = @n WHERE Id = @id",
            ("@n", 5), ("@id", vacancy.Id));

        _output.WriteLine(
            $"T11c (increase 2→5): success={increase.Success}; error={increase.ErrorNumber}");

        Assert.True(increase.Success, increase.Message);
        Assert.Equal(
            5,
            await ScalarIntAsync(
                "SELECT NumberOfOpenings FROM JobVacancies WHERE Id = @id",
                ("@id", vacancy.Id)));
    }

    // =========================================================
    // T12. Multi-row openings reduction
    // =========================================================

    [Fact]
    public async Task T12_MultiRowOpeningsReduction_InvalidFailsAtomically_ValidSucceeds()
    {
        await using var setup = _environment.CreateActor();
        var (_, _, vacancy1) = await SeedVacancyAsync(setup.Context, 3);
        var (_, _, vacancy2) = await SeedVacancyAsync(setup.Context, 2);

        await SeedHelper.CreateHiredApplicationAsync(
            setup.Context, vacancy1, SeedHelper.NextTag());
        await SeedHelper.CreateHiredApplicationAsync(
            setup.Context, vacancy1, SeedHelper.NextTag());

        var invalid = await TryRawAsync(
            "UPDATE JobVacancies SET NumberOfOpenings = 1 " +
            "WHERE Id IN (@v1, @v2)",
            ("@v1", vacancy1.Id), ("@v2", vacancy2.Id));

        _output.WriteLine(
            $"T12a (multi-row to 1; v1 has 2 hired): success={invalid.Success}; error={invalid.ErrorNumber}");

        Assert.False(invalid.Success);
        Assert.Equal(50002, invalid.ErrorNumber);
        Assert.Equal(
            3,
            await ScalarIntAsync(
                "SELECT NumberOfOpenings FROM JobVacancies WHERE Id = @id",
                ("@id", vacancy1.Id)));
        Assert.Equal(
            2,
            await ScalarIntAsync(
                "SELECT NumberOfOpenings FROM JobVacancies WHERE Id = @id",
                ("@id", vacancy2.Id)));

        var valid = await TryRawAsync(
            "UPDATE JobVacancies SET NumberOfOpenings = NumberOfOpenings - 1 " +
            "WHERE Id IN (@v1, @v2)",
            ("@v1", vacancy1.Id), ("@v2", vacancy2.Id));

        _output.WriteLine(
            $"T12b (multi-row −1; both valid): success={valid.Success}; error={valid.ErrorNumber}");

        Assert.True(valid.Success, valid.Message);
        Assert.Equal(
            2,
            await ScalarIntAsync(
                "SELECT NumberOfOpenings FROM JobVacancies WHERE Id = @id",
                ("@id", vacancy1.Id)));
        Assert.Equal(
            1,
            await ScalarIntAsync(
                "SELECT NumberOfOpenings FROM JobVacancies WHERE Id = @id",
                ("@id", vacancy2.Id)));
    }

    // =========================================================
    // T13. Concurrent hiring vs openings reduction
    // =========================================================

    [Fact]
    public async Task T13_ConcurrentHireVsOpeningsReduction_InvariantHolds()
    {
        await using var setup = _environment.CreateActor();
        var (_, _, vacancy) = await SeedVacancyAsync(setup.Context, 2);

        await SeedHelper.CreateHiredApplicationAsync(
            setup.Context, vacancy, SeedHelper.NextTag());
        var offerApp = await SeedHelper.CreateOfferApplicationAsync(
            setup.Context, vacancy, SeedHelper.NextTag());

        var outcomes = await ConcurrencyGate.RunConcurrently(
            () => TryRawAsync(HireSql, ("@id", offerApp)),
            () => TryRawAsync(
                "UPDATE JobVacancies SET NumberOfOpenings = 1 WHERE Id = @id",
                ("@id", vacancy.Id)));

        var hire = outcomes[0].Value;
        var reduce = outcomes[1].Value;

        _output.WriteLine(
            $"T13: hire success={hire.Success} err={hire.ErrorNumber} ({outcomes[0].ElapsedMs}ms); " +
            $"reduce success={reduce.Success} err={reduce.ErrorNumber} ({outcomes[1].ElapsedMs}ms)");

        foreach (var outcome in new[] { hire, reduce })
        {
            if (!outcome.Success)
            {
                Assert.True(
                    outcome.ErrorNumber is 50001 or 50002 or 1205,
                    $"Unexpected error number {outcome.ErrorNumber}: {outcome.Message}");
            }
        }

        Assert.False(
            hire.Success && reduce.Success,
            "Both operations cannot succeed: reduction to 1 opening " +
            "plus a new hire would exceed capacity.");

        await using var verify = _environment.CreateActor();
        var hiredCount = await SeedHelper.HiredCountAsync(verify.Context, vacancy.Id);
        var openings = await ScalarIntAsync(
            "SELECT NumberOfOpenings FROM JobVacancies WHERE Id = @id",
            ("@id", vacancy.Id));

        _output.WriteLine(
            $"T13 final state: hiredCount={hiredCount}; numberOfOpenings={openings}");

        Assert.True(
            hiredCount <= openings,
            $"Invariant violated: hiredCount={hiredCount} > openings={openings}.");
    }
}
