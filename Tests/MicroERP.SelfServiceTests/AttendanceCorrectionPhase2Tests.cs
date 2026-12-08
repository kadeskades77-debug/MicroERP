using System.Text.Json;
using AutoMapper;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Mappings;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.DTOs;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.Services;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.Validators;
using MicroERP.Application.Features.EmployeeAttendance.AttendanceLogs.Calculators;
using MicroERP.Domin.Entities.EmployeeAttendance;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Entities.Payrolls;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;
using MicroERP.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MicroERP.SelfServiceTests;

// Attendance correction Phase 2 facts run against an ephemeral LocalDB
// database because ApproveAsync uses ExecuteUpdateAsync and
// BeginTransactionAsync, which the InMemory EF provider cannot run.
// All test classes that share the single disposable LocalDB database
// (MicroERP_CorrectionPhase2_Test) must join this collection so xunit
// never runs them in parallel against the same database name.
[CollectionDefinition("CorrectionPhase2Tests")]
public sealed class CorrectionPhase2TestsCollection
{
}

public sealed class CorrectionPhase2TestEnvironment : IDisposable
{
    public const string DatabaseName = "MicroERP_CorrectionPhase2_Test";

    public static readonly string ConnectionString =
        $"Server=(localdb)\\MSSQLLocalDB;Database={DatabaseName};" +
        "Trusted_Connection=True;TrustServerCertificate=True;" +
        "Connect Timeout=60;Command Timeout=300";

    private const string MasterConnectionString =
        "Server=(localdb)\\MSSQLLocalDB;Database=master;" +
        "Trusted_Connection=True;TrustServerCertificate=True;" +
        "Connect Timeout=60;Command Timeout=300";

    private readonly DbContextOptions<ApplicationDbContext> _options;

    private readonly Microsoft.Data.SqlClient.SqlConnection _keepAlive;

    public CorrectionPhase2TestEnvironment()
    {
        ExecuteMaster(
            "IF DB_ID(N'" + DatabaseName + "') IS NOT NULL " +
            "BEGIN " +
            "ALTER DATABASE [" + DatabaseName + "] " +
            "SET SINGLE_USER WITH ROLLBACK IMMEDIATE; " +
            "DROP DATABASE [" + DatabaseName + "]; " +
            "END");

        _options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(ConnectionString, sql => sql.CommandTimeout(300))
            .Options;

        using (var context = new ApplicationDbContext(_options))
        {
            context.Database.EnsureCreated();
        }

        _keepAlive = new Microsoft.Data.SqlClient.SqlConnection(ConnectionString);
        _keepAlive.Open();
    }

    public CorrectionPhase2Harness CreateHarness() => new(_options);

    public void Dispose()
    {
        _keepAlive.Dispose();
        Microsoft.Data.SqlClient.SqlConnection.ClearAllPools();

        ExecuteMaster(
            "IF DB_ID(N'" + DatabaseName + "') IS NOT NULL " +
            "BEGIN " +
            "ALTER DATABASE [" + DatabaseName + "] " +
            "SET SINGLE_USER WITH ROLLBACK IMMEDIATE; " +
            "DROP DATABASE [" + DatabaseName + "]; " +
            "END");
    }

    private static void ExecuteMaster(string sql)
    {
        using var connection = new SqlConnection(MasterConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}

public sealed class CorrectionPhase2Harness : IDisposable
{
    public ApplicationDbContext Context { get; }

    public FakeCurrentUser CurrentUser { get; }

    public CapturingAuditService Audit { get; }

    public AttendanceCorrectionService Service { get; }

    public CorrectionPhase2Harness(
        DbContextOptions<ApplicationDbContext> options)
    {
        CurrentUser = new FakeCurrentUser();
        Context = new ApplicationDbContext(options, CurrentUser);
        Audit = new CapturingAuditService();

        var mapperConfiguration = new MapperConfiguration(
            configuration =>
                configuration.AddProfile<AttendanceCorrectionProfile>());

        var mapper = mapperConfiguration.CreateMapper();

        Service = new AttendanceCorrectionService(
            Context,
            new StubAttendanceCalculator(),
            mapper,
            Audit,
            CurrentUser,
            new CreateAttendanceCorrectionValidator(),
            new RejectAttendanceCorrectionValidator());
    }

    public void Dispose()
    {
        Context.Dispose();
    }
}

public sealed class FakeCurrentUser : ICurrentUserService
{
    public string? UserId { get; set; } = "correction-test-reviewer";

    public string? UserName { get; set; } = "correction-test-reviewer";

    public bool IsAuthenticated { get; set; } = true;
}

public sealed class CapturedAuditCall
{
    public string Action { get; init; } = null!;

    public string EntityName { get; init; } = null!;

    public string? EntityId { get; init; }

    public string? OldValuesJson { get; init; }

    public string? NewValuesJson { get; init; }
}

public sealed class CapturingAuditService : IAuditService
{
    private readonly List<CapturedAuditCall> _calls = new();

    public IReadOnlyList<CapturedAuditCall> Calls => _calls;

    public Task<Result<PagedResult<AuditLogDto>>> GetAllAsync(
        AuditLogFilterDto dto) =>
        Task.FromResult(Result<PagedResult<AuditLogDto>>.Failure("noop"));

    public Task<Result<AuditLogDetailsDto>> GetByIdAsync(int id) =>
        Task.FromResult(Result<AuditLogDetailsDto>.Failure("noop"));

    public Task<Result<PagedResult<AuditLogDto>>> GetByEmployeeIdAsync(
        int employeeId,
        int pageNumber = 1,
        int pageSize = 20) =>
        Task.FromResult(Result<PagedResult<AuditLogDto>>.Failure("noop"));

    public Task<Result<PagedResult<AuditLogDto>>> GetByUserIdAsync(
        string userId,
        int pageNumber = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Result<PagedResult<AuditLogDto>>.Failure("noop"));

    public Task LogAsync(
        string action,
        string entityName,
        string? entityId = null,
        object? oldValues = null,
        object? newValues = null,
        CancellationToken cancellationToken = default)
    {
        _calls.Add(new CapturedAuditCall
        {
            Action = action,
            EntityName = entityName,
            EntityId = entityId,
            OldValuesJson =
                oldValues is null
                    ? null
                    : JsonSerializer.Serialize(oldValues),
            NewValuesJson =
                newValues is null
                    ? null
                    : JsonSerializer.Serialize(newValues)
        });

        return Task.CompletedTask;
    }
}

// No-op calculator so ApproveAsync can complete without dragging in
// holiday/overtime dependencies. ApproveAsync only forwards calculator
// errors into the audit narrative, so doing nothing is a valid default.
public sealed class StubAttendanceCalculator : IAttendanceCalculator
{
    public Task CalculateAsync(
        AttendanceRecord attendance,
        List<string>? errors = null,
        CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
}

[Collection("CorrectionPhase2Tests")]
public sealed class AttendanceCorrectionPhase2Tests
    : IClassFixture<CorrectionPhase2TestEnvironment>,
      IDisposable
{
    // Monday. ApproveAsync has no weekend/holiday logic; the date only
    // anchors the transaction timestamps.
    private static readonly DateOnly AttendanceDate = new(2026, 10, 26);

    private readonly CorrectionPhase2TestEnvironment _environment;

    private readonly CorrectionPhase2Harness _harness;

    public AttendanceCorrectionPhase2Tests(
        CorrectionPhase2TestEnvironment environment)
    {
        _environment = environment;
        _harness = environment.CreateHarness();
    }

    public void Dispose()
    {
        _harness.Dispose();
    }

    [Fact]
    public async Task Approve_Succeeds_And_Writes_Contract_Compliant_Audit()
    {
        _harness.CurrentUser.UserId = "reviewer-approve-audit";

        const string longReason =
            "Approved after verifying device logs and the shift roster; the " +
            "employee actually worked the full shift but the wall-mounted " +
            "kiosk failed to record the check-out punch, confirmed by the " +
            "security gate report ATT-2026-0042.";

        Assert.True(longReason.Length > 100);

        var graph = SeedPendingCorrection(
            "requester-approve-audit",
            longReason);

        var result = await _harness.Service.ApproveAsync(
            graph.CorrectionId);

        Assert.True(result.Success, result.Message);
        Assert.True(result.Data);

        _harness.Context.ChangeTracker.Clear();

        var correction = _harness.Context.AttendanceCorrections
            .AsNoTracking()
            .Single(x => x.Id == graph.CorrectionId);

        var attendance = _harness.Context.AttendanceRecords
            .AsNoTracking()
            .Single(x => x.Id == graph.AttendanceId);

        Assert.Equal(
            AttendanceCorrectionStatus.Approved,
            correction.Status);

        Assert.Equal(AttendanceStatus.Present, attendance.Status);

        Assert.Equal(
            AttendanceDate.ToDateTime(new TimeOnly(8, 5)),
            GetLastCheckInTime(graph.AttendanceId));

        Assert.Equal(
            AttendanceDate.ToDateTime(new TimeOnly(16, 0)),
            GetLastCheckOutTime(graph.AttendanceId));

        Assert.Single(_harness.Audit.Calls);

        var approveAudit = Assert.Single(
            _harness.Audit.Calls,
            x => x.Action == "Approve");

        Assert.Equal("AttendanceCorrection", approveAudit.EntityName);

        Assert.True(approveAudit.EntityName.Length <= 100);

        Assert.Equal(
            graph.CorrectionId.ToString(),
            approveAudit.EntityId);

        Assert.NotNull(approveAudit.OldValuesJson);
        Assert.NotNull(approveAudit.NewValuesJson);

        using var oldValues =
            JsonDocument.Parse(approveAudit.OldValuesJson);

        Assert.Equal(
            (int)AttendanceStatus.MissingCheckOut,
            oldValues.RootElement.GetProperty("Status").GetInt32());

        using var newValues =
            JsonDocument.Parse(approveAudit.NewValuesJson);

        var newValuesElement = newValues.RootElement;

        Assert.Equal(
            (int)AttendanceCorrectionStatus.Approved,
            newValuesElement.GetProperty("Status").GetInt32());

        Assert.Equal(
            longReason,
            newValuesElement.GetProperty("Reason").GetString());

        Assert.Equal(
            "reviewer-approve-audit",
            newValuesElement.GetProperty("ApprovedByUserId").GetString());
    }

    [Fact]
    public async Task Reject_Succeeds_And_Writes_Contract_Compliant_Audit()
    {
        _harness.CurrentUser.UserId = "reviewer-reject-audit";

        const string longRejectionReason =
            "Rejected because the submitted punch times contradict the " +
            "device log export and the official shift roster for that day; " +
            "please re-submit with a supervisor confirmation reference, " +
            "ticket ATT-2026-0043.";

        Assert.True(longRejectionReason.Length > 100);

        var graph = SeedPendingCorrection(
            "requester-reject-audit",
            "Original correction reason.");

        var result = await _harness.Service.RejectAsync(
            graph.CorrectionId,
            longRejectionReason);

        Assert.True(result.Success, result.Message);

        _harness.Context.ChangeTracker.Clear();

        var correction = _harness.Context.AttendanceCorrections
            .AsNoTracking()
            .Single(x => x.Id == graph.CorrectionId);

        var attendance = _harness.Context.AttendanceRecords
            .AsNoTracking()
            .Single(x => x.Id == graph.AttendanceId);

        Assert.Equal(
            AttendanceCorrectionStatus.Rejected,
            correction.Status);

        Assert.Equal(longRejectionReason, correction.RejectionReason);

        Assert.Equal(
            AttendanceStatus.MissingCheckOut,
            attendance.Status);

        Assert.Single(_harness.Audit.Calls);

        var rejectAudit = Assert.Single(
            _harness.Audit.Calls,
            x => x.Action == "Reject");

        Assert.Equal("AttendanceCorrection", rejectAudit.EntityName);

        Assert.True(rejectAudit.EntityName.Length <= 100);

        Assert.Equal(
            graph.CorrectionId.ToString(),
            rejectAudit.EntityId);

        Assert.NotNull(rejectAudit.OldValuesJson);
        Assert.NotNull(rejectAudit.NewValuesJson);

        using var oldValues =
            JsonDocument.Parse(rejectAudit.OldValuesJson);

        Assert.Equal(
            (int)AttendanceCorrectionStatus.Pending,
            oldValues.RootElement.GetProperty("Status").GetInt32());

        using var newValues =
            JsonDocument.Parse(rejectAudit.NewValuesJson);

        var newValuesElement = newValues.RootElement;

        Assert.Equal(
            (int)AttendanceCorrectionStatus.Rejected,
            newValuesElement.GetProperty("Status").GetInt32());

        Assert.Equal(
            longRejectionReason,
            newValuesElement
                .GetProperty("RejectionReason")
                .GetString());
    }

    [Fact]
    public async Task Approve_Fails_When_Reviewer_Is_RequestedBy()
    {
        _harness.CurrentUser.UserId = "self-reviewer-approve";

        var graph = SeedPendingCorrection(
            "self-reviewer-approve",
            "Correction requested by the same user.");

        var result = await _harness.Service.ApproveAsync(
            graph.CorrectionId);

        Assert.False(result.Success);

        Assert.Equal(
            "You cannot approve your own attendance correction.",
            result.Message);

        _harness.Context.ChangeTracker.Clear();

        var correction = _harness.Context.AttendanceCorrections
            .AsNoTracking()
            .Single(x => x.Id == graph.CorrectionId);

        var attendance = _harness.Context.AttendanceRecords
            .AsNoTracking()
            .Single(x => x.Id == graph.AttendanceId);

        Assert.Equal(
            AttendanceCorrectionStatus.Pending,
            correction.Status);

        Assert.Null(correction.ApprovedByUserId);
        Assert.Null(correction.ApprovedOn);

        Assert.Equal(
            AttendanceStatus.MissingCheckOut,
            attendance.Status);

        Assert.Empty(_harness.Audit.Calls);
    }

    [Fact]
    public async Task Reject_Fails_When_Reviewer_Is_RequestedBy()
    {
        _harness.CurrentUser.UserId = "self-reviewer-reject";

        var graph = SeedPendingCorrection(
            "self-reviewer-reject",
            "Correction requested by the same user.");

        var result = await _harness.Service.RejectAsync(
            graph.CorrectionId,
            "Self rejection attempt.");

        Assert.False(result.Success);

        Assert.Equal(
            "You cannot reject your own attendance correction.",
            result.Message);

        _harness.Context.ChangeTracker.Clear();

        var correction = _harness.Context.AttendanceCorrections
            .AsNoTracking()
            .Single(x => x.Id == graph.CorrectionId);

        Assert.Equal(
            AttendanceCorrectionStatus.Pending,
            correction.Status);

        Assert.Null(correction.RejectionReason);

        Assert.Empty(_harness.Audit.Calls);
    }

    [Fact]
    public async Task Approve_Allowed_When_Legacy_Requester_Unknown()
    {
        _harness.CurrentUser.UserId = "legacy-reviewer";

        var graph = SeedPendingCorrection(
            string.Empty,
            "Legacy correction created before requester tracking.");

        var result = await _harness.Service.ApproveAsync(
            graph.CorrectionId);

        Assert.True(result.Success, result.Message);

        Assert.DoesNotContain(
            "your own",
            result.Message);

        _harness.Context.ChangeTracker.Clear();

        var correction = _harness.Context.AttendanceCorrections
            .AsNoTracking()
            .Single(x => x.Id == graph.CorrectionId);

        Assert.Equal(
            AttendanceCorrectionStatus.Approved,
            correction.Status);

        Assert.Equal(
            "legacy-reviewer",
            correction.ApprovedByUserId);
    }

    [Fact]
    public async Task Validator_Rejects_Undefined_ShiftNumber()
    {
        var validator = new CreateAttendanceCorrectionValidator();

        var dto = new CreateAttendanceCorrectionDto
        {
            AttendanceRecordId = 1,
            NewCheckIn = new TimeOnly(8, 0),
            NewCheckOut = new TimeOnly(16, 0),
            ShiftNumber = (ShiftNumber)99,
            Reason = "Payload with an undefined shift.",
        };

        var result = await validator.ValidateAsync(dto);

        Assert.False(result.IsValid);

        Assert.Contains(
            result.Errors,
            x =>
                x.ErrorMessage ==
                "Shift number is not a valid shift.");
    }

    [Fact]
    public async Task Validator_Requires_Ordered_Times_For_First_And_Shift_Two()
    {
        var validator = new CreateAttendanceCorrectionValidator();

        var missingCheckOut = new CreateAttendanceCorrectionDto
        {
            AttendanceRecordId = 1,
            NewCheckIn = new TimeOnly(8, 0),
            ShiftNumber = ShiftNumber.First,
            Reason = "First shift missing check-out.",
        };

        var missingResult =
            await validator.ValidateAsync(missingCheckOut);

        Assert.False(missingResult.IsValid);

        Assert.Contains(
            missingResult.Errors,
            x =>
                x.ErrorMessage ==
                "New check-in and new check-out are required for the selected shift.");

        var equalTimes = new CreateAttendanceCorrectionDto
        {
            AttendanceRecordId = 1,
            NewCheckIn = new TimeOnly(10, 0),
            NewCheckOut = new TimeOnly(10, 0),
            ShiftNumber = ShiftNumber.First,
            Reason = "First shift with equal punch times.",
        };

        var equalResult = await validator.ValidateAsync(equalTimes);

        Assert.False(equalResult.IsValid);

        Assert.Contains(
            equalResult.Errors,
            x =>
                x.ErrorMessage ==
                "New check-out must be after new check-in.");

        // D2 (approved): the validator has no schedule access, so raw
        // chronological order is not decidable there — a pair such as
        // 22:00 -> 06:00 is a valid overnight correction. Reversed
        // day-shift pairs therefore pass the validator and are rejected
        // by the service against the actual work schedule
        // (see Service_Rejects_Reversed_Day_Shift_Times).
        var reversedFirst = new CreateAttendanceCorrectionDto
        {
            AttendanceRecordId = 1,
            NewCheckIn = new TimeOnly(12, 0),
            NewCheckOut = new TimeOnly(9, 0),
            ShiftNumber = ShiftNumber.First,
            Reason = "First shift with reversed punch times.",
        };

        var reversedFirstResult =
            await validator.ValidateAsync(reversedFirst);

        Assert.True(reversedFirstResult.IsValid, string.Join(
            Environment.NewLine,
            reversedFirstResult.Errors.Select(x => x.ErrorMessage)));

        var missingCheckIn = new CreateAttendanceCorrectionDto
        {
            AttendanceRecordId = 1,
            NewCheckOut = new TimeOnly(16, 0),
            ShiftNumber = ShiftNumber.Second,
            Reason = "Second shift missing check-in.",
        };

        var missingCheckInResult =
            await validator.ValidateAsync(missingCheckIn);

        Assert.False(missingCheckInResult.IsValid);

        Assert.Contains(
            missingCheckInResult.Errors,
            x =>
                x.ErrorMessage ==
                "New check-in and new check-out are required for the selected shift.");

        var reversedSecond = new CreateAttendanceCorrectionDto
        {
            AttendanceRecordId = 1,
            NewCheckIn = new TimeOnly(20, 0),
            NewCheckOut = new TimeOnly(19, 0),
            ShiftNumber = ShiftNumber.Second,
            Reason = "Second shift with reversed punch times.",
        };

        var reversedSecondResult =
            await validator.ValidateAsync(reversedSecond);

        // D2 (approved): same deferral to the service as reversedFirst.
        Assert.True(reversedSecondResult.IsValid, string.Join(
            Environment.NewLine,
            reversedSecondResult.Errors.Select(x => x.ErrorMessage)));
    }

    // Domin.Enums.ShiftNumber only defines None/First/Second; there is
    // no Overnight member server-side, so the undefined-value payload
    // must fail the defined-value rule. A defined First-shift
    // cross-midnight pair (22:00 -> 06:00) now passes the validator
    // under the approved overnight decision (D2): the validator has no
    // schedule access, so window bounds and shift-relative ordering are
    // enforced by the service
    // (see Service_Enforces_Overnight_Window_And_Ordering).
    [Fact]
    public async Task Validator_Rejects_Undefined_Overnight_ShiftNumber()
    {
        var validator = new CreateAttendanceCorrectionValidator();

        var overnight = new CreateAttendanceCorrectionDto
        {
            AttendanceRecordId = 1,
            NewCheckIn = new TimeOnly(22, 0),
            NewCheckOut = new TimeOnly(6, 0),
            ShiftNumber = (ShiftNumber)3,
            Reason = "Overnight cross-midnight payload.",
        };

        var overnightResult = await validator.ValidateAsync(overnight);

        Assert.False(overnightResult.IsValid);

        Assert.Contains(
            overnightResult.Errors,
            x =>
                x.ErrorMessage ==
                "Shift number is not a valid shift.");

        var crossMidnightFirst = new CreateAttendanceCorrectionDto
        {
            AttendanceRecordId = 1,
            NewCheckIn = new TimeOnly(22, 0),
            NewCheckOut = new TimeOnly(6, 0),
            ShiftNumber = ShiftNumber.First,
            Reason = "Cross-midnight first shift payload.",
        };

        var crossMidnightResult =
            await validator.ValidateAsync(crossMidnightFirst);

        // D2 (approved): cross-midnight times are valid at the validator
        // layer; the service validates them against the work schedule.
        Assert.True(crossMidnightResult.IsValid, string.Join(
            Environment.NewLine,
            crossMidnightResult.Errors.Select(x => x.ErrorMessage)));
    }

    [Fact]
    public async Task Validator_AdditionalTime_None_Ordering()
    {
        var validator = new CreateAttendanceCorrectionValidator();

        // Service parity: ValidateAdditionalTime only rejects a
        // check-out before the check-in for additional time.
        var reversed = new CreateAttendanceCorrectionDto
        {
            AttendanceRecordId = 1,
            NewCheckIn = new TimeOnly(10, 0),
            NewCheckOut = new TimeOnly(9, 0),
            ShiftNumber = ShiftNumber.None,
            Reason = "Reversed additional time.",
        };

        var reversedResult = await validator.ValidateAsync(reversed);

        Assert.False(reversedResult.IsValid);

        Assert.Contains(
            reversedResult.Errors,
            x =>
                x.ErrorMessage ==
                "New check-out must be after new check-in.");

        var equalTimes = new CreateAttendanceCorrectionDto
        {
            AttendanceRecordId = 1,
            NewCheckIn = new TimeOnly(10, 0),
            NewCheckOut = new TimeOnly(10, 0),
            ShiftNumber = ShiftNumber.None,
            Reason = "Additional time with equal punch times.",
        };

        var equalResult = await validator.ValidateAsync(equalTimes);

        Assert.True(equalResult.IsValid, string.Join(
            Environment.NewLine,
            equalResult.Errors.Select(x => x.ErrorMessage)));

        var oneSided = new CreateAttendanceCorrectionDto
        {
            AttendanceRecordId = 1,
            NewCheckIn = new TimeOnly(22, 0),
            ShiftNumber = ShiftNumber.None,
            Reason = "Single-sided additional time.",
        };

        var oneSidedResult = await validator.ValidateAsync(oneSided);

        Assert.True(oneSidedResult.IsValid, string.Join(
            Environment.NewLine,
            oneSidedResult.Errors.Select(x => x.ErrorMessage)));
    }

    [Fact]
    public async Task Approve_Fails_When_Payroll_Period_Closed()
    {
        _harness.CurrentUser.UserId = "closed-period-reviewer";

        var attendanceDate = new DateOnly(2026, 3, 5);

        var graph = SeedPendingCorrection(
            "closed-period-requester",
            "Correction inside a closed payroll period.",
            attendanceDate);

        SeedPayrollPeriod(
            2026,
            3,
            new DateOnly(2026, 3, 1),
            new DateOnly(2026, 3, 31),
            PayrollPeriodStatus.Closed);

        var result = await _harness.Service.ApproveAsync(
            graph.CorrectionId);

        Assert.False(result.Success);

        Assert.Equal(
            "Cannot approve an attendance correction for closed payroll period 2026-03.",
            result.Message);

        _harness.Context.ChangeTracker.Clear();

        var correction = _harness.Context.AttendanceCorrections
            .AsNoTracking()
            .Single(x => x.Id == graph.CorrectionId);

        var attendance = _harness.Context.AttendanceRecords
            .AsNoTracking()
            .Single(x => x.Id == graph.AttendanceId);

        Assert.Equal(
            AttendanceCorrectionStatus.Pending,
            correction.Status);

        Assert.Null(correction.ApprovedByUserId);
        Assert.Null(correction.ApprovedOn);

        Assert.Equal(
            AttendanceStatus.MissingCheckOut,
            attendance.Status);

        Assert.Empty(_harness.Audit.Calls);
    }

    [Fact]
    public async Task Approve_Succeeds_When_Payroll_Period_Open()
    {
        _harness.CurrentUser.UserId = "open-period-reviewer";

        var attendanceDate = new DateOnly(2026, 4, 7);

        var graph = SeedPendingCorrection(
            "open-period-requester",
            "Correction inside an open payroll period.",
            attendanceDate);

        SeedPayrollPeriod(
            2026,
            4,
            new DateOnly(2026, 4, 1),
            new DateOnly(2026, 4, 30),
            PayrollPeriodStatus.Open);

        var result = await _harness.Service.ApproveAsync(
            graph.CorrectionId);

        Assert.True(result.Success, result.Message);

        _harness.Context.ChangeTracker.Clear();

        var correction = _harness.Context.AttendanceCorrections
            .AsNoTracking()
            .Single(x => x.Id == graph.CorrectionId);

        Assert.Equal(
            AttendanceCorrectionStatus.Approved,
            correction.Status);

        Assert.Equal(
            "open-period-reviewer",
            correction.ApprovedByUserId);
    }

    [Fact]
    public async Task Approve_Succeeds_When_No_Covering_Period()
    {
        _harness.CurrentUser.UserId = "no-period-reviewer";

        var attendanceDate = new DateOnly(2026, 6, 11);

        var graph = SeedPendingCorrection(
            "no-period-requester",
            "Correction with no payroll period covering the date.",
            attendanceDate);

        var result = await _harness.Service.ApproveAsync(
            graph.CorrectionId);

        Assert.True(result.Success, result.Message);

        _harness.Context.ChangeTracker.Clear();

        var correction = _harness.Context.AttendanceCorrections
            .AsNoTracking()
            .Single(x => x.Id == graph.CorrectionId);

        Assert.Equal(
            AttendanceCorrectionStatus.Approved,
            correction.Status);
    }

    [Fact]
    public async Task Reject_Succeeds_When_Payroll_Period_Closed()
    {
        _harness.CurrentUser.UserId = "closed-period-reject-reviewer";

        var attendanceDate = new DateOnly(2026, 5, 9);

        var graph = SeedPendingCorrection(
            "closed-period-reject-requester",
            "Correction inside a closed payroll period.",
            attendanceDate);

        SeedPayrollPeriod(
            2026,
            5,
            new DateOnly(2026, 5, 1),
            new DateOnly(2026, 5, 31),
            PayrollPeriodStatus.Closed);

        var result = await _harness.Service.RejectAsync(
            graph.CorrectionId,
            "Rejection must not be blocked by a closed payroll period.");

        Assert.True(result.Success, result.Message);

        _harness.Context.ChangeTracker.Clear();

        var correction = _harness.Context.AttendanceCorrections
            .AsNoTracking()
            .Single(x => x.Id == graph.CorrectionId);

        Assert.Equal(
            AttendanceCorrectionStatus.Rejected,
            correction.Status);

        Assert.Equal(
            "Rejection must not be blocked by a closed payroll period.",
            correction.RejectionReason);

        Assert.Single(_harness.Audit.Calls);

        Assert.Single(
            _harness.Audit.Calls,
            x => x.Action == "Reject");
    }

    [Fact]
    public async Task Concurrent_Reject_Only_One_Wins()
    {
        using var rivalHarness = _environment.CreateHarness();

        _harness.CurrentUser.UserId = "reject-race-reviewer-a";
        rivalHarness.CurrentUser.UserId = "reject-race-reviewer-b";

        const string reasonA =
            "Reviewer A rejected this correction during the race.";
        const string reasonB =
            "Reviewer B rejected this correction during the race.";

        var graph = SeedPendingCorrection(
            "reject-race-requester",
            "Correction requested before the concurrent rejects.");

        var (first, second) = await RunRejectsConcurrently(
            () =>
                _harness.Service.RejectAsync(
                    graph.CorrectionId,
                    reasonA),
            () =>
                rivalHarness.Service.RejectAsync(
                    graph.CorrectionId,
                    reasonB));

        var successes = new[] { first, second }
            .Where(x => x.Success)
            .ToList();

        var failures = new[] { first, second }
            .Where(x => !x.Success)
            .ToList();

        Assert.Single(successes);
        Assert.Single(failures);

        Assert.Equal(
            "Correction already processed",
            failures[0].Message);

        var winnerReason = first.Success ? reasonA : reasonB;

        _harness.Context.ChangeTracker.Clear();

        var correction = _harness.Context.AttendanceCorrections
            .AsNoTracking()
            .Single(x => x.Id == graph.CorrectionId);

        Assert.Equal(
            AttendanceCorrectionStatus.Rejected,
            correction.Status);

        Assert.Equal(winnerReason, correction.RejectionReason);

        var winnerAudit =
            first.Success ? _harness.Audit : rivalHarness.Audit;

        var loserAudit =
            first.Success ? rivalHarness.Audit : _harness.Audit;

        Assert.Single(winnerAudit.Calls, x => x.Action == "Reject");

        Assert.DoesNotContain(
            loserAudit.Calls,
            x => x.Action == "Reject");
    }

    [Fact]
    public async Task Reject_Fails_When_Already_Approved()
    {
        _harness.CurrentUser.UserId = "approved-then-reject-reviewer";

        var graph = SeedPendingCorrection(
            "approved-then-reject-requester",
            "Correction approved before the reject attempt.");

        var approveResult = await _harness.Service.ApproveAsync(
            graph.CorrectionId);

        Assert.True(approveResult.Success, approveResult.Message);

        var rejectResult = await _harness.Service.RejectAsync(
            graph.CorrectionId,
            "Reject attempt after approval.");

        Assert.False(rejectResult.Success);

        Assert.Equal(
            "Correction already processed",
            rejectResult.Message);

        _harness.Context.ChangeTracker.Clear();

        var correction = _harness.Context.AttendanceCorrections
            .AsNoTracking()
            .Single(x => x.Id == graph.CorrectionId);

        Assert.Equal(
            AttendanceCorrectionStatus.Approved,
            correction.Status);

        Assert.Null(correction.RejectionReason);

        Assert.Single(_harness.Audit.Calls);

        Assert.Single(
            _harness.Audit.Calls,
            x => x.Action == "Approve");
    }

    [Fact]
    public async Task Approve_Fails_When_Already_Rejected()
    {
        _harness.CurrentUser.UserId = "rejected-then-approve-reviewer";

        var graph = SeedPendingCorrection(
            "rejected-then-approve-requester",
            "Correction rejected before the approve attempt.");

        var rejectResult = await _harness.Service.RejectAsync(
            graph.CorrectionId,
            "Rejected before the approve attempt.");

        Assert.True(rejectResult.Success, rejectResult.Message);

        var approveResult = await _harness.Service.ApproveAsync(
            graph.CorrectionId);

        Assert.False(approveResult.Success);

        Assert.Equal(
            "Correction already processed",
            approveResult.Message);

        _harness.Context.ChangeTracker.Clear();

        var correction = _harness.Context.AttendanceCorrections
            .AsNoTracking()
            .Single(x => x.Id == graph.CorrectionId);

        Assert.Equal(
            AttendanceCorrectionStatus.Rejected,
            correction.Status);

        Assert.Null(correction.ApprovedByUserId);
        Assert.Null(correction.ApprovedOn);

        Assert.Single(_harness.Audit.Calls);

        Assert.Single(
            _harness.Audit.Calls,
            x => x.Action == "Reject");
    }

    [Fact]
    public async Task Approve_Updates_Only_Correction_Shift_Punches()
    {
        _harness.CurrentUser.UserId = "shift-punch-reviewer";

        var graph = SeedMultiShiftCorrection();

        var result = await _harness.Service.ApproveAsync(
            graph.CorrectionId);

        Assert.True(result.Success, result.Message);

        _harness.Context.ChangeTracker.Clear();

        var correction = _harness.Context.AttendanceCorrections
            .AsNoTracking()
            .Single(x => x.Id == graph.CorrectionId);

        Assert.Equal(
            AttendanceCorrectionStatus.Approved,
            correction.Status);

        var transactions = _harness.Context.AttendanceTransactions
            .AsNoTracking()
            .Where(x => x.AttendanceRecordId == graph.AttendanceId)
            .ToList();

        Assert.Equal(4, transactions.Count);

        var firstCheckIn = transactions.Single(x =>
            x.ShiftNumber == ShiftNumber.First &&
            x.Type == AttendanceTransactionType.CheckIn);

        var firstCheckOut = transactions.Single(x =>
            x.ShiftNumber == ShiftNumber.First &&
            x.Type == AttendanceTransactionType.CheckOut);

        var secondCheckIn = transactions.Single(x =>
            x.ShiftNumber == ShiftNumber.Second &&
            x.Type == AttendanceTransactionType.CheckIn);

        var secondCheckOut = transactions.Single(x =>
            x.ShiftNumber == ShiftNumber.Second &&
            x.Type == AttendanceTransactionType.CheckOut);

        Assert.Equal(
            AttendanceDate.ToDateTime(new TimeOnly(15, 0)),
            secondCheckIn.TransactionTime);

        Assert.Equal(
            AttendanceDate.ToDateTime(new TimeOnly(19, 0)),
            secondCheckOut.TransactionTime);

        Assert.Equal(
            AttendanceDate.ToDateTime(new TimeOnly(8, 5)),
            firstCheckIn.TransactionTime);

        Assert.Equal(
            AttendanceDate.ToDateTime(new TimeOnly(12, 0)),
            firstCheckOut.TransactionTime);
    }

    [Fact]
    public async Task Validator_Integration_Invalid_Shift_Rejected_By_Service()
    {
        _harness.CurrentUser.UserId = "invalid-shift-reviewer";

        var dto = new CreateAttendanceCorrectionDto
        {
            AttendanceRecordId = 1,
            NewCheckIn = new TimeOnly(8, 0),
            NewCheckOut = new TimeOnly(16, 0),
            ShiftNumber = (ShiftNumber)99,
            Reason = "Payload with an undefined shift.",
        };

        var result = await _harness.Service.CreateAsync(dto);

        Assert.False(result.Success);

        Assert.Contains(
            "Shift number is not a valid shift.",
            result.Message);
    }

    // D1 (approved): a correction must carry a new check-in or check-out
    // time; a status-only payload is rejected before any record lookup.
    [Fact]
    public async Task Create_Fails_When_StatusOnly()
    {
        _harness.CurrentUser.UserId = "status-only-creator";

        var dto = new CreateAttendanceCorrectionDto
        {
            AttendanceRecordId = 1,
            NewStatus = AttendanceStatus.Present,
            ShiftNumber = ShiftNumber.First,
            Reason = "Status-only correction request.",
        };

        var result = await _harness.Service.CreateAsync(dto);

        Assert.False(result.Success);

        Assert.Contains(
            "Status-only corrections are not supported.",
            result.Message);
    }

    // D2 (approved): reversed day-shift times are rejected by the
    // service against the employee's actual schedule, because the
    // validator defers ordering (see the updated validator facts).
    [Fact]
    public async Task Service_Rejects_Reversed_Day_Shift_Times()
    {
        _harness.CurrentUser.UserId = "day-reversed-creator";

        var graph = SeedPendingCorrection(
            "day-reversed-requester",
            "Seed record for a reversed day-shift create.",
            includePendingCorrection: false);

        var dto = new CreateAttendanceCorrectionDto
        {
            AttendanceRecordId = graph.AttendanceId,
            NewCheckIn = new TimeOnly(12, 0),
            NewCheckOut = new TimeOnly(9, 0),
            ShiftNumber = ShiftNumber.First,
            Reason = "First shift with reversed punch times.",
        };

        var result = await _harness.Service.CreateAsync(dto);

        Assert.False(result.Success);

        Assert.Equal(
            "New check-out must be after new check-in.",
            result.Message);
    }

    // D2 (approved): overnight shifts are validated against a
    // shift-relative window and ordering — pairs outside the window or
    // in shift-relative reverse order fail; a wraparound pair succeeds.
    [Fact]
    public async Task Service_Enforces_Overnight_Window_And_Ordering()
    {
        _harness.CurrentUser.UserId = "overnight-creator";

        var overnightSchedule = new WorkSchedule
        {
            Name = "Overnight",
            FirstShiftStart = new TimeOnly(22, 0),
            FirstShiftEnd = new TimeOnly(6, 0),
            MinimumWorkMinutes = 480,
        };

        var graph = SeedPendingCorrection(
            "overnight-seed-requester",
            "Seed record on an overnight schedule.",
            includePendingCorrection: false,
            scheduleOverride: overnightSchedule);

        // 12:00 sits strictly between the 06:00 end and 22:00 start.
        var outOfWindow = await _harness.Service.CreateAsync(
            new CreateAttendanceCorrectionDto
            {
                AttendanceRecordId = graph.AttendanceId,
                NewCheckIn = new TimeOnly(12, 0),
                NewCheckOut = new TimeOnly(22, 0),
                ShiftNumber = ShiftNumber.First,
                Reason = "Overnight pair outside the shift window.",
            });

        Assert.False(outOfWindow.Success);

        Assert.Equal(
            "Correction time must be inside the selected shift.",
            outOfWindow.Message);

        // 06:00 is 480 minutes into the shift; 22:00 is offset 0, so
        // the check-out precedes the check-in in shift-relative time.
        var reversed = await _harness.Service.CreateAsync(
            new CreateAttendanceCorrectionDto
            {
                AttendanceRecordId = graph.AttendanceId,
                NewCheckIn = new TimeOnly(6, 0),
                NewCheckOut = new TimeOnly(22, 0),
                ShiftNumber = ShiftNumber.First,
                Reason = "Overnight pair in shift-relative reverse order.",
            });

        Assert.False(reversed.Success);

        Assert.Equal(
            "New check-out must be after new check-in.",
            reversed.Message);

        // Wraparound pair 22:00 -> 06:00 is inside the window and
        // ordered in shift-relative time (0 -> 480).
        var valid = await _harness.Service.CreateAsync(
            new CreateAttendanceCorrectionDto
            {
                AttendanceRecordId = graph.AttendanceId,
                NewCheckIn = new TimeOnly(22, 0),
                NewCheckOut = new TimeOnly(6, 0),
                ShiftNumber = ShiftNumber.First,
                Reason = "Valid overnight correction.",
            });

        Assert.True(valid.Success, valid.Message);
    }

    // Phase 1: a successful create must return the fully populated DTO
    // without depending on EF relationship fixup for the new correction.
    [Fact]
    public async Task Create_Succeeds_And_Returns_Populated_Dto()
    {
        _harness.CurrentUser.UserId = "create-success-user";

        var graph = SeedPendingCorrection(
            "create-success-requester",
            "Seed record for a successful create.",
            includePendingCorrection: false);

        var dto = new CreateAttendanceCorrectionDto
        {
            AttendanceRecordId = graph.AttendanceId,
            NewCheckIn = new TimeOnly(8, 0),
            NewCheckOut = new TimeOnly(16, 0),
            ShiftNumber = ShiftNumber.First,
            NewStatus = AttendanceStatus.Present,
            Reason = "Successful create returns a populated DTO.",
        };

        var result = await _harness.Service.CreateAsync(dto);

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);

        var created = result.Data!;

        Assert.True(created.Id > 0);
        Assert.Equal(graph.AttendanceId, created.AttendanceRecordId);
        Assert.True(created.EmployeeId > 0);
        Assert.False(string.IsNullOrWhiteSpace(created.EmployeeName));
        Assert.Equal(AttendanceDate, created.Date);

        Assert.Equal(dto.NewCheckIn, created.NewCheckIn);
        Assert.Equal(dto.NewCheckOut, created.NewCheckOut);
        Assert.Equal(AttendanceStatus.Present, created.NewStatus);

        Assert.Equal(new TimeOnly(8, 5), created.OldCheckIn);
        Assert.Equal(new TimeOnly(12, 0), created.OldCheckOut);
        Assert.Equal(AttendanceStatus.MissingCheckOut, created.OldStatus);

        Assert.Equal(dto.Reason, created.Reason);
        Assert.Equal("create-success-user", created.RequestedByUserId);
        Assert.Equal(
            AttendanceCorrectionStatus.Pending,
            created.Status);
        Assert.NotEqual(default, created.CreatedOn);
    }

    // Phase 1: a soft-deleted Employee is hidden by the global query
    // filter. Because the attendance -> employee navigation is required,
    // EF drops the attendance row as well, so the service still returns a
    // business failure (never a NullReferenceException) and must not
    // bypass the soft-delete filter to resurrect the employee.
    [Fact]
    public async Task Create_Fails_When_Employee_Is_SoftDeleted_Without_Throwing()
    {
        _harness.CurrentUser.UserId = "soft-deleted-employee-user";

        var graph = SeedPendingCorrection(
            "soft-deleted-employee-requester",
            "Seed record whose employee will be soft-deleted.",
            includePendingCorrection: false);

        var attendance = _harness.Context.AttendanceRecords
            .First(x => x.Id == graph.AttendanceId);

        var employee = _harness.Context.Employees
            .First(x => x.Id == attendance.EmployeeId);

        employee.IsDeleted = true;

        _harness.Context.SaveChanges();
        _harness.Context.ChangeTracker.Clear();

        var dto = new CreateAttendanceCorrectionDto
        {
            AttendanceRecordId = graph.AttendanceId,
            NewCheckIn = new TimeOnly(8, 0),
            NewCheckOut = new TimeOnly(16, 0),
            ShiftNumber = ShiftNumber.First,
            Reason = "Create against a soft-deleted employee.",
        };

        var result = await _harness.Service.CreateAsync(dto);

        Assert.False(result.Success);
        Assert.Contains("Attendance record not found", result.Message);

        Assert.Equal(
            0,
            await _harness.Context.AttendanceCorrections
                .CountAsync(x =>
                    x.AttendanceRecordId == graph.AttendanceId));
    }

    [Fact]
    public async Task Create_SecondShift_Captures_SecondShift_OldTimes()
    {
        _harness.CurrentUser.UserId = "multi-shift-second-creator";

        var graph = SeedMultiShiftCorrection(
            includePendingCorrection: false);

        var result = await _harness.Service.CreateAsync(
            new CreateAttendanceCorrectionDto
            {
                AttendanceRecordId = graph.AttendanceId,
                NewCheckIn = new TimeOnly(15, 0),
                NewCheckOut = new TimeOnly(19, 0),
                ShiftNumber = ShiftNumber.Second,
                Reason = "Second shift snapshot.",
            });

        Assert.True(result.Success, result.Message);

        Assert.Equal(new TimeOnly(14, 0), result.Data!.OldCheckIn);
        Assert.Equal(new TimeOnly(18, 0), result.Data!.OldCheckOut);
    }

    [Fact]
    public async Task Create_FirstShift_Captures_FirstShift_OldTimes()
    {
        _harness.CurrentUser.UserId = "multi-shift-first-creator";

        var graph = SeedMultiShiftCorrection(
            includePendingCorrection: false);

        var result = await _harness.Service.CreateAsync(
            new CreateAttendanceCorrectionDto
            {
                AttendanceRecordId = graph.AttendanceId,
                NewCheckIn = new TimeOnly(9, 0),
                NewCheckOut = new TimeOnly(13, 0),
                ShiftNumber = ShiftNumber.First,
                Reason = "First shift snapshot.",
            });

        Assert.True(result.Success, result.Message);

        Assert.Equal(new TimeOnly(8, 5), result.Data!.OldCheckIn);
        Assert.Equal(new TimeOnly(12, 0), result.Data!.OldCheckOut);
    }

    [Fact]
    public async Task Approve_Succeeds_When_Only_Other_Shift_Changes()
    {
        _harness.CurrentUser.UserId = "other-shift-reviewer";

        var graph = SeedMultiShiftCorrection();

        var firstCheckIn = _harness.Context.AttendanceTransactions
            .Single(x =>
                x.AttendanceRecordId == graph.AttendanceId &&
                x.ShiftNumber == ShiftNumber.First &&
                x.Type == AttendanceTransactionType.CheckIn);

        firstCheckIn.TransactionTime =
            AttendanceDate.ToDateTime(new TimeOnly(8, 30));

        await _harness.Context.SaveChangesAsync();
        _harness.Context.ChangeTracker.Clear();

        var result = await _harness.Service.ApproveAsync(
            graph.CorrectionId);

        Assert.True(result.Success, result.Message);
    }

    [Fact]
    public async Task Approve_Fails_When_Selected_Shift_Changes()
    {
        _harness.CurrentUser.UserId = "selected-shift-reviewer";

        var graph = SeedMultiShiftCorrection();

        var secondCheckIn = _harness.Context.AttendanceTransactions
            .Single(x =>
                x.AttendanceRecordId == graph.AttendanceId &&
                x.ShiftNumber == ShiftNumber.Second &&
                x.Type == AttendanceTransactionType.CheckIn);

        secondCheckIn.TransactionTime =
            AttendanceDate.ToDateTime(new TimeOnly(14, 30));

        await _harness.Context.SaveChangesAsync();
        _harness.Context.ChangeTracker.Clear();

        var result = await _harness.Service.ApproveAsync(
            graph.CorrectionId);

        Assert.False(result.Success);
        Assert.Equal(
            "Attendance record has changed since the correction was requested",
            result.Message);
    }

    [Fact]
    public async Task Create_NoneShift_Preserves_Day_Level_OldTimes()
    {
        _harness.CurrentUser.UserId = "none-shift-creator";

        var graph = SeedMultiShiftCorrection(
            includePendingCorrection: false);

        var result = await _harness.Service.CreateAsync(
            new CreateAttendanceCorrectionDto
            {
                AttendanceRecordId = graph.AttendanceId,
                NewCheckIn = new TimeOnly(22, 30),
                NewCheckOut = new TimeOnly(23, 30),
                ShiftNumber = ShiftNumber.None,
                Reason = "Additional time outside both shifts.",
            });

        Assert.True(result.Success, result.Message);

        Assert.Equal(new TimeOnly(8, 5), result.Data!.OldCheckIn);
        Assert.Equal(new TimeOnly(18, 0), result.Data!.OldCheckOut);
    }

    [Fact]
    public async Task Create_SelectedShift_Without_Punches_Leaves_OldTimes_Null()
    {
        _harness.CurrentUser.UserId = "empty-shift-creator";

        var schedule = new WorkSchedule
        {
            Name = "Two shifts",
            FirstShiftStart = new TimeOnly(8, 0),
            FirstShiftEnd = new TimeOnly(16, 0),
            SecondShiftStart = new TimeOnly(14, 0),
            SecondShiftEnd = new TimeOnly(22, 0),
            MinimumWorkMinutes = 480,
        };

        var graph = SeedPendingCorrection(
            "empty-shift-requester",
            "Seed record with only First-shift punches.",
            includePendingCorrection: false,
            scheduleOverride: schedule);

        var result = await _harness.Service.CreateAsync(
            new CreateAttendanceCorrectionDto
            {
                AttendanceRecordId = graph.AttendanceId,
                NewCheckIn = new TimeOnly(15, 0),
                NewCheckOut = new TimeOnly(19, 0),
                ShiftNumber = ShiftNumber.Second,
                Reason = "Second shift has no existing punches.",
            });

        Assert.True(result.Success, result.Message);

        Assert.Null(result.Data!.OldCheckIn);
        Assert.Null(result.Data!.OldCheckOut);
    }

    [Fact]
    public async Task Create_Multiple_Punches_Picks_Deterministic_First_And_Last()
    {
        _harness.CurrentUser.UserId = "multiple-punch-creator";

        var graph = SeedPendingCorrection(
            "multiple-punch-requester",
            "Seed record for deterministic punch selection.",
            includePendingCorrection: false);

        _harness.Context.AttendanceTransactions.AddRange(
            new AttendanceTransaction
            {
                AttendanceRecordId = graph.AttendanceId,
                ShiftNumber = ShiftNumber.First,
                Type = AttendanceTransactionType.CheckIn,
                TransactionTime =
                    AttendanceDate.ToDateTime(new TimeOnly(7, 55)),
            },
            new AttendanceTransaction
            {
                AttendanceRecordId = graph.AttendanceId,
                ShiftNumber = ShiftNumber.First,
                Type = AttendanceTransactionType.CheckOut,
                TransactionTime =
                    AttendanceDate.ToDateTime(new TimeOnly(13, 30)),
            },
            new AttendanceTransaction
            {
                AttendanceRecordId = graph.AttendanceId,
                ShiftNumber = ShiftNumber.First,
                Type = AttendanceTransactionType.CheckOut,
                TransactionTime =
                    AttendanceDate.ToDateTime(new TimeOnly(11, 0)),
            });

        await _harness.Context.SaveChangesAsync();

        var result = await _harness.Service.CreateAsync(
            new CreateAttendanceCorrectionDto
            {
                AttendanceRecordId = graph.AttendanceId,
                NewCheckIn = new TimeOnly(9, 0),
                NewCheckOut = new TimeOnly(15, 0),
                ShiftNumber = ShiftNumber.First,
                Reason = "Multiple punches on the same shift.",
            });

        Assert.True(result.Success, result.Message);

        Assert.Equal(new TimeOnly(7, 55), result.Data!.OldCheckIn);
        Assert.Equal(new TimeOnly(13, 30), result.Data!.OldCheckOut);
    }

    private sealed record CorrectionSeedGraph(
        int AttendanceId,
        int CorrectionId);

    // Minimal valid graph for ApproveAsync/RejectAsync:
    // Department + Employee (+ user) + WorkSchedule + AttendanceRecord +
    // CheckIn/CheckOut transactions + pending AttendanceCorrection whose
    // Old* values match the current attendance/transaction state so the
    // staleness check passes. Department Code/NameAr/NameEn and
    // Employee.UserId are unique in the schema, so every seed gets a
    // unique suffix because all tests share one database.
    private CorrectionSeedGraph SeedPendingCorrection(
        string requestedByUserId,
        string reason,
        DateOnly? date = null,
        bool includePendingCorrection = true,
        WorkSchedule? scheduleOverride = null)
    {
        var attendanceDate = date ?? AttendanceDate;

        var suffix = Guid.NewGuid().ToString("N")[..8];

        var schedule = scheduleOverride ?? new WorkSchedule
        {
            Name = "Standard",
            FirstShiftStart = new TimeOnly(8, 0),
            FirstShiftEnd = new TimeOnly(16, 0),
            MinimumWorkMinutes = 480,
        };

        var department = new Department
        {
            Code = "D" + suffix,
            NameAr = "Engineering " + suffix,
            NameEn = "Engineering " + suffix,
        };

        var user = new ApplicationUser
        {
            Id = "emp-user-" + suffix,
            UserName = "emp-user-" + suffix,
            FullName = "Test Employee " + suffix,
        };

        var employee = new Employee
        {
            Phone = "0500000000",
            Salary = 10000m,
            HireDate = new DateTime(2024, 1, 1),
            UserId = user.Id,
            User = user,
            Department = department,
            WorkSchedule = schedule,
        };

        var attendance = new AttendanceRecord
        {
            Employee = employee,
            Date = attendanceDate,
            Status = AttendanceStatus.MissingCheckOut,
        };

        _harness.Context.AttendanceRecords.Add(attendance);
        _harness.Context.SaveChanges();

        _harness.Context.AttendanceTransactions.AddRange(
            new AttendanceTransaction
            {
                AttendanceRecordId = attendance.Id,
                ShiftNumber = ShiftNumber.First,
                Type = AttendanceTransactionType.CheckIn,
                TransactionTime =
                    attendanceDate.ToDateTime(new TimeOnly(8, 5)),
            },
            new AttendanceTransaction
            {
                AttendanceRecordId = attendance.Id,
                ShiftNumber = ShiftNumber.First,
                Type = AttendanceTransactionType.CheckOut,
                TransactionTime =
                    attendanceDate.ToDateTime(new TimeOnly(12, 0)),
            });

        _harness.Context.SaveChanges();

        var correction = new AttendanceCorrection
        {
            AttendanceRecordId = attendance.Id,

            OldCheckIn = new TimeOnly(8, 5),
            OldCheckOut = new TimeOnly(12, 0),
            OldStatus = AttendanceStatus.MissingCheckOut,

            NewCheckIn = new TimeOnly(8, 5),
            NewCheckOut = new TimeOnly(16, 0),
            NewStatus = AttendanceStatus.Present,

            ShiftNumber = ShiftNumber.First,

            Reason = reason,

            Status = AttendanceCorrectionStatus.Pending,

            RequestedByUserId = requestedByUserId,
        };

        if (includePendingCorrection)
        {
            _harness.Context.AttendanceCorrections.Add(correction);
            _harness.Context.SaveChanges();
        }

        return new CorrectionSeedGraph(
            attendance.Id,
            correction.Id);
    }

    private void SeedPayrollPeriod(
        int year,
        int month,
        DateOnly startDate,
        DateOnly endDate,
        PayrollPeriodStatus status)
    {
        var period = new PayrollPeriod
        {
            Year = year,
            Month = month,
            Status = status,
            StartDate = startDate,
            EndDate = endDate,
        };

        _harness.Context.PayrollPeriods.Add(period);
        _harness.Context.SaveChanges();
    }

    // Two shifts on one day. Transactions are inserted so the
    // day-level first CheckIn and last CheckOut belong to the First
    // shift: the legacy unfiltered selection would overwrite those
    // First-shift punches while leaving the Second-shift punches the
    // correction targets untouched.
    private CorrectionSeedGraph SeedMultiShiftCorrection(
        bool includePendingCorrection = true)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];

        var schedule = new WorkSchedule
        {
            Name = "Standard",
            FirstShiftStart = new TimeOnly(8, 0),
            FirstShiftEnd = new TimeOnly(16, 0),
            SecondShiftStart = new TimeOnly(14, 0),
            SecondShiftEnd = new TimeOnly(22, 0),
            MinimumWorkMinutes = 480,
        };

        var department = new Department
        {
            Code = "D" + suffix,
            NameAr = "Engineering " + suffix,
            NameEn = "Engineering " + suffix,
        };

        var user = new ApplicationUser
        {
            Id = "emp-user-" + suffix,
            UserName = "emp-user-" + suffix,
            FullName = "Test Employee " + suffix,
        };

        var employee = new Employee
        {
            Phone = "0500000000",
            Salary = 10000m,
            HireDate = new DateTime(2024, 1, 1),
            UserId = user.Id,
            User = user,
            Department = department,
            WorkSchedule = schedule,
        };

        var attendance = new AttendanceRecord
        {
            Employee = employee,
            Date = AttendanceDate,
            Status = AttendanceStatus.MissingCheckOut,
        };

        _harness.Context.AttendanceRecords.Add(attendance);
        _harness.Context.SaveChanges();

        _harness.Context.AttendanceTransactions.AddRange(
            new AttendanceTransaction
            {
                AttendanceRecordId = attendance.Id,
                ShiftNumber = ShiftNumber.First,
                Type = AttendanceTransactionType.CheckIn,
                TransactionTime =
                    AttendanceDate.ToDateTime(new TimeOnly(8, 5)),
            },
            new AttendanceTransaction
            {
                AttendanceRecordId = attendance.Id,
                ShiftNumber = ShiftNumber.Second,
                Type = AttendanceTransactionType.CheckIn,
                TransactionTime =
                    AttendanceDate.ToDateTime(new TimeOnly(14, 0)),
            },
            new AttendanceTransaction
            {
                AttendanceRecordId = attendance.Id,
                ShiftNumber = ShiftNumber.Second,
                Type = AttendanceTransactionType.CheckOut,
                TransactionTime =
                    AttendanceDate.ToDateTime(new TimeOnly(18, 0)),
            },
            new AttendanceTransaction
            {
                AttendanceRecordId = attendance.Id,
                ShiftNumber = ShiftNumber.First,
                Type = AttendanceTransactionType.CheckOut,
                TransactionTime =
                    AttendanceDate.ToDateTime(new TimeOnly(12, 0)),
            });

        _harness.Context.SaveChanges();

        var correction = new AttendanceCorrection
        {
            AttendanceRecordId = attendance.Id,

            // Shift-scoped snapshot for the Second shift.
            OldCheckIn = new TimeOnly(14, 0),
            OldCheckOut = new TimeOnly(18, 0),
            OldStatus = AttendanceStatus.MissingCheckOut,

            NewCheckIn = new TimeOnly(15, 0),
            NewCheckOut = new TimeOnly(19, 0),
            NewStatus = AttendanceStatus.Present,

            ShiftNumber = ShiftNumber.Second,

            Reason = "Second shift punch correction.",

            Status = AttendanceCorrectionStatus.Pending,

            RequestedByUserId = "second-shift-requester",
        };

        if (includePendingCorrection)
        {
            _harness.Context.AttendanceCorrections.Add(correction);
            _harness.Context.SaveChanges();
        }

        return new CorrectionSeedGraph(
            attendance.Id,
            correction.Id);
    }

    // Same mechanics as ConcurrencyGate.RunConcurrently in
    // Tests\MicroERP.ConcurrencyTests\TestInfrastructure.cs: both
    // operations wait on one TaskCompletionSource so they start
    // together on the thread pool.
    private static async Task<(Result<bool> First, Result<bool> Second)>
        RunRejectsConcurrently(
            Func<Task<Result<bool>>> first,
            Func<Task<Result<bool>>> second)
    {
        var gate = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var firstTask = Task.Run(async () =>
        {
            await gate.Task;

            return await first();
        });

        var secondTask = Task.Run(async () =>
        {
            await gate.Task;

            return await second();
        });

        gate.SetResult();

        await Task.WhenAll(firstTask, secondTask);

        return (await firstTask, await secondTask);
    }

    private DateTime? GetLastCheckInTime(int attendanceId) =>
        _harness.Context.AttendanceTransactions
            .AsNoTracking()
            .Where(x =>
                x.AttendanceRecordId == attendanceId &&
                x.Type == AttendanceTransactionType.CheckIn)
            .Select(x => (DateTime?)x.TransactionTime)
            .ToList()
            .LastOrDefault();

    private DateTime? GetLastCheckOutTime(int attendanceId) =>
        _harness.Context.AttendanceTransactions
            .AsNoTracking()
            .Where(x =>
                x.AttendanceRecordId == attendanceId &&
                x.Type == AttendanceTransactionType.CheckOut)
            .Select(x => (DateTime?)x.TransactionTime)
            .ToList()
            .LastOrDefault();
}
