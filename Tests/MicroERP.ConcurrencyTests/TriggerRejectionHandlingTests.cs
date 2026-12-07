using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MicroERP.Application.Features.Recruitment.Applications.Queries;
using MicroERP.Application.Features.Recruitment.Hiring.Services;
using MicroERP.Application.Features.Recruitment.JobVacancies.DTOs;
using MicroERP.Application.Features.Recruitment.JobVacancies.Queries;
using MicroERP.Application.Features.Recruitment.JobVacancies.Services;
using MicroERP.Application.Features.Positions.Queries;
using MicroERP.Domin.Entities.Recruitment;
using MicroERP.Domin.Enums;
using MicroERP.Persistence.Queries;
using MicroERP.Persistence.Services;
using Xunit;
using Xunit.Abstractions;

namespace MicroERP.ConcurrencyTests;

// R2-1: service-boundary handling of trigger rejections.
// TR_TRG_JobApplications_HiringCapacity (SQL error 50001) and
// TR_TRG_JobVacancies_OpeningsGuard (SQL error 50002) must surface
// friendly failure messages and structured ILogger warnings instead of
// the pre-R2-1 generic "An unexpected error occurred." swallow.
[Collection("SqlServerTests")]
public sealed class TriggerRejectionHandlingTests : IClassFixture<TestEnvironment>
{
    private readonly TestEnvironment _environment;

    private readonly ITestOutputHelper _output;

    public TriggerRejectionHandlingTests(
        TestEnvironment environment,
        ITestOutputHelper output)
    {
        _environment = environment;
        _output = output;
    }

    private const string GenericFailureMessage =
        "An unexpected error occurred.";

    private const string CapacityMessage =
        "No available openings remain for this vacancy.";

    private const string OpeningsMessage =
        "Number of openings cannot be reduced below the " +
        "current hired count.";

    private static HiringService CreateHiringService(
        MicroERP.Persistence.ApplicationDbContext context,
        ILogger<HiringService> logger) =>
        new(
            context,
            new PositionAssignmentLock(context, new UnitOfWork(context)),
            new JobApplicationQueries(context),
            new NoOpJobVacancyService(),
            new EmployeeQueries(context),
            new PositionQueries(context),
            new NoOpLeaveBalanceGenerator(),
            new ThrowingIdentityService(),
            new NoOpAuditService(),
            new NoOpNotificationService(),
            new FakeCurrentUser(),
            logger);

    private static JobVacancyService CreateVacancyService(
        MicroERP.Persistence.ApplicationDbContext context,
        ILogger<JobVacancyService> logger) =>
        new(
            context,
            new JobVacancyQueries(context),
            new NoOpAuditService(),
            new NoOpNotificationService(),
            logger);

    private static SqlException? FindSqlException(Exception exception)
    {
        for (Exception? current = exception;
             current is not null;
             current = current.InnerException)
        {
            if (current is SqlException sqlException)
            {
                return sqlException;
            }
        }

        return null;
    }

    private static async Task UpdateOpeningsRawAsync(
        int vacancyId,
        int numberOfOpenings)
    {
        await using var connection =
            new SqlConnection(TestEnvironment.ConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText =
            "UPDATE JobVacancies SET NumberOfOpenings = @openings " +
            "WHERE Id = @id";
        command.Parameters.AddWithValue("@openings", numberOfOpenings);
        command.Parameters.AddWithValue("@id", vacancyId);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<int> FreshOpeningsAsync(int vacancyId)
    {
        await using var verify = _environment.CreateActor();
        var vacancy = await verify.Context.JobVacancies
            .AsNoTracking()
            .FirstAsync(x => x.Id == vacancyId);
        return vacancy.NumberOfOpenings;
    }

    private void DumpLogs(CapturingLogger<HiringService> logger)
    {
        foreach (var entry in logger.Entries)
        {
            _output.WriteLine($"log[{entry.Level}]: {entry.Message}");
        }
    }

    private void DumpLogs(CapturingLogger<JobVacancyService> logger)
    {
        foreach (var entry in logger.Entries)
        {
            _output.WriteLine($"log[{entry.Level}]: {entry.Message}");
        }
    }

    // =========================================================
    // R21a. Hire rejected by TR_TRG_JobApplications_HiringCapacity
    // (SQL error 50001) through the real HiringService.HireAsync path.
    //
    // Deterministic single-writer construction: the hire context tracks
    // the vacancy while NumberOfOpenings is still 2, then an external
    // connection legally reduces it to 1 (hired=1, so the openings
    // guard allows it). Both application-level gates compare against
    // the stale tracked value (2) and pass; the database trigger
    // recounts under UPDLOCK, sees hired(2) > openings(1), and throws
    // 50001 at the final SaveChanges inside the position-lock
    // transaction.
    // =========================================================

    [Fact]
    public async Task R21a_Hire_RejectedByCapacityTrigger_FriendlyFailure_AndLogged50001()
    {
        await using var setup = _environment.CreateActor();
        await SeedHelper.EnsureEmployeePermissionGroupAsync(setup.Context);

        var tag = SeedHelper.NextTag();
        var department =
            await SeedHelper.CreateDepartmentAsync(setup.Context, tag);
        var position = await SeedHelper.CreatePositionAsync(
            setup.Context, tag, PositionAssignmentType.Multiple);
        var vacancy = await SeedHelper.CreateVacancyAsync(
            setup.Context, department, position, 2, tag);

        await SeedHelper.CreateHiredApplicationAsync(
            setup.Context, vacancy, SeedHelper.NextTag());
        var offerApp = await SeedHelper.CreateOfferApplicationAsync(
            setup.Context, vacancy, SeedHelper.NextTag());

        // Track application + vacancy (openings=2) in the hire context.
        await setup.Context.JobApplications
            .Include(x => x.JobVacancy)
            .FirstAsync(x => x.Id == offerApp);

        // External legal reduction 2 -> 1 (trigger2 allows: hired 1 > 1
        // is false).
        await UpdateOpeningsRawAsync(vacancy.Id, 1);

        var logger = new CapturingLogger<HiringService>();
        var hiringService = CreateHiringService(setup.Context, logger);

        var result = await hiringService.HireAsync(offerApp);

        _output.WriteLine($"R21a: hire={result.Success}:{result.Message}");
        DumpLogs(logger);

        Assert.False(result.Success);
        Assert.Equal(CapacityMessage, result.Message);
        Assert.NotEqual(GenericFailureMessage, result.Message);

        var warning = Assert.Single(
            logger.Entries, e => e.Level == LogLevel.Warning);
        Assert.Contains("50001", warning.Message);
        Assert.Contains(offerApp.ToString(), warning.Message);
        Assert.NotNull(warning.Exception);

        await using var verify = _environment.CreateActor();
        Assert.Equal(
            1, await SeedHelper.HiredCountAsync(verify.Context, vacancy.Id));

        var freshApp = await verify.Context.JobApplications
            .AsNoTracking()
            .FirstAsync(x => x.Id == offerApp);
        Assert.Equal(ApplicationStatus.Offer, freshApp.Status);

        Assert.Equal(1, await FreshOpeningsAsync(vacancy.Id));
    }

    // =========================================================
    // R21b. Openings reduction rejected by
    // TR_TRG_JobVacancies_OpeningsGuard (SQL error 50002) through the
    // real JobVacancyService.UpdateAsync path, plus an observed raw
    // exception-shape probe (DbUpdateException -> SqlException).
    // =========================================================

    [Fact]
    public async Task R21b_OpeningsReduction_RejectedByGuardTrigger_FriendlyFailure_AndLogged50002()
    {
        await using var setup = _environment.CreateActor();

        var tag = SeedHelper.NextTag();
        var department =
            await SeedHelper.CreateDepartmentAsync(setup.Context, tag);
        var position = await SeedHelper.CreatePositionAsync(
            setup.Context, tag, PositionAssignmentType.Multiple);
        var vacancy = await SeedHelper.CreateVacancyAsync(
            setup.Context, department, position, 2, tag);

        await SeedHelper.CreateHiredApplicationAsync(
            setup.Context, vacancy, SeedHelper.NextTag());
        await SeedHelper.CreateHiredApplicationAsync(
            setup.Context, vacancy, SeedHelper.NextTag());

        // Shape probe on a separate context: the same invalid
        // reduction must fail with DbUpdateException wrapping a
        // SqlException whose Number is 50002.
        await using (var probe = _environment.CreateActor())
        {
            var probeVacancy = await probe.Context.JobVacancies
                .FirstAsync(x => x.Id == vacancy.Id);
            probeVacancy.NumberOfOpenings = 1;

            DbUpdateException? rawException = null;

            try
            {
                await probe.Context.SaveChangesAsync();
            }
            catch (DbUpdateException ex)
            {
                rawException = ex;
            }

            Assert.NotNull(rawException);

            var sqlException = FindSqlException(rawException!);
            Assert.NotNull(sqlException);

            _output.WriteLine(
                $"R21b shape: {rawException!.GetType().Name} -> " +
                $"{rawException.InnerException?.GetType().Name}; " +
                $"SqlError={sqlException!.Number}");

            Assert.Equal(50002, sqlException.Number);
        }

        var logger = new CapturingLogger<JobVacancyService>();
        var vacancyService = CreateVacancyService(setup.Context, logger);

        var result = await vacancyService.UpdateAsync(
            vacancy.Id,
            new UpdateJobVacancyDto { NumberOfOpenings = 1 });

        _output.WriteLine($"R21b: update={result.Success}:{result.Message}");
        DumpLogs(logger);

        Assert.False(result.Success);
        Assert.Equal(OpeningsMessage, result.Message);
        Assert.NotEqual(GenericFailureMessage, result.Message);

        var warning = Assert.Single(
            logger.Entries, e => e.Level == LogLevel.Warning);
        Assert.Contains("50002", warning.Message);
        Assert.Contains(vacancy.Id.ToString(), warning.Message);
        Assert.NotNull(warning.Exception);

        Assert.Equal(2, await FreshOpeningsAsync(vacancy.Id));
    }

    // =========================================================
    // R21c. An unrelated SQL error (unique filtered index 2601 on
    // double-hiring one candidate) must keep the existing generic
    // failure behavior and must not be logged as a trigger rejection.
    // =========================================================

    [Fact]
    public async Task R21c_UnrelatedSqlError_StillGenericFailure_NoTriggerWarning()
    {
        await using var setup = _environment.CreateActor();
        await SeedHelper.EnsureEmployeePermissionGroupAsync(setup.Context);

        var tag = SeedHelper.NextTag();
        var department =
            await SeedHelper.CreateDepartmentAsync(setup.Context, tag);
        var position = await SeedHelper.CreatePositionAsync(
            setup.Context, tag, PositionAssignmentType.Multiple);
        var vacancyA = await SeedHelper.CreateVacancyAsync(
            setup.Context, department, position, 1, tag);
        var vacancyB = await SeedHelper.CreateVacancyAsync(
            setup.Context, department, position, 2, SeedHelper.NextTag());

        // Candidate already Hired on vacancy A.
        var hiredAppId = await SeedHelper.CreateHiredApplicationAsync(
            setup.Context, vacancyA, SeedHelper.NextTag());
        var hiredApp = await setup.Context.JobApplications
            .FirstAsync(x => x.Id == hiredAppId);

        // Second, hireable application for the SAME candidate on
        // vacancy B (capacity is sufficient, so both gates pass).
        var offerApp = new JobApplication
        {
            JobVacancyId = vacancyB.Id,
            CandidateId = hiredApp.CandidateId,
            Status = ApplicationStatus.Offer,
            AppliedOn = DateTime.UtcNow.AddDays(-2)
        };
        setup.Context.JobApplications.Add(offerApp);
        await setup.Context.SaveChangesAsync();

        setup.Context.JobOffers.Add(new JobOffer
        {
            JobApplicationId = offerApp.Id,
            Salary = 5000m,
            StartDate = DateTime.UtcNow.AddDays(7),
            Status = OfferStatus.Accepted
        });
        await setup.Context.SaveChangesAsync();

        var logger = new CapturingLogger<HiringService>();
        var hiringService = CreateHiringService(setup.Context, logger);

        var result = await hiringService.HireAsync(offerApp.Id);

        _output.WriteLine($"R21c: hire={result.Success}:{result.Message}");
        DumpLogs(logger);

        Assert.False(result.Success);
        Assert.Equal(GenericFailureMessage, result.Message);
        Assert.DoesNotContain(
            logger.Entries, e => e.Level == LogLevel.Warning);
    }

    // =========================================================
    // R21d. Existing application-level validations are unchanged: the
    // C2 capacity gate keeps its exact message and produces no trigger
    // warning; the openings < 1 validation is untouched.
    // =========================================================

    [Fact]
    public async Task R21d_ApplicationLevelValidations_Unchanged()
    {
        await using var setup = _environment.CreateActor();
        await SeedHelper.EnsureEmployeePermissionGroupAsync(setup.Context);

        var tag = SeedHelper.NextTag();
        var department =
            await SeedHelper.CreateDepartmentAsync(setup.Context, tag);
        var position = await SeedHelper.CreatePositionAsync(
            setup.Context, tag, PositionAssignmentType.Multiple);
        var vacancy = await SeedHelper.CreateVacancyAsync(
            setup.Context, department, position, 1, tag);

        await SeedHelper.CreateHiredApplicationAsync(
            setup.Context, vacancy, SeedHelper.NextTag());
        var offerApp = await SeedHelper.CreateOfferApplicationAsync(
            setup.Context, vacancy, SeedHelper.NextTag());

        var hireLogger = new CapturingLogger<HiringService>();
        var hiringService = CreateHiringService(setup.Context, hireLogger);

        var hireResult = await hiringService.HireAsync(offerApp);

        _output.WriteLine(
            $"R21d hire: {hireResult.Success}:{hireResult.Message}");

        // C2 gate (pre-lock) rejects before any trigger involvement.
        Assert.False(hireResult.Success);
        Assert.Equal(CapacityMessage, hireResult.Message);
        Assert.DoesNotContain(
            hireLogger.Entries, e => e.Level == LogLevel.Warning);

        var vacancyLogger = new CapturingLogger<JobVacancyService>();
        var vacancyService =
            CreateVacancyService(setup.Context, vacancyLogger);

        var updateResult = await vacancyService.UpdateAsync(
            vacancy.Id,
            new UpdateJobVacancyDto { NumberOfOpenings = 0 });

        _output.WriteLine(
            $"R21d update: {updateResult.Success}:{updateResult.Message}");

        Assert.False(updateResult.Success);
        Assert.Equal(
            "Number of openings must be at least 1.",
            updateResult.Message);
        Assert.DoesNotContain(
            vacancyLogger.Entries, e => e.Level == LogLevel.Warning);

        Assert.Equal(1, await FreshOpeningsAsync(vacancy.Id));
    }

    private sealed class CapturingLogger<T> : ILogger<T>
    {
        public sealed record Entry(
            LogLevel Level,
            string Message,
            Exception? Exception);

        public List<Entry> Entries { get; } = new();

        public IDisposable? BeginScope<TState>(
            TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Entries.Add(
                new Entry(logLevel, formatter(state, exception), exception));
        }
    }
}
