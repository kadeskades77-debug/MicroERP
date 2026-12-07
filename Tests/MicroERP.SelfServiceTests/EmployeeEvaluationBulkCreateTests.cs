using AutoMapper;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs.Dashboard;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.Interfaces;
using MicroERP.Application.Features.EmployeeEvaluations;
using MicroERP.Application.Features.EmployeeEvaluations.Mapping;
using MicroERP.Application.Features.EmployeeEvaluations.Services;
using MicroERP.Application.Features.EmployeeEvaluations.Validators;
using MicroERP.Application.Features.Notifications.DTOs;
using MicroERP.Application.Features.Notifications.Interfaces;
using MicroERP.Domin.Entities.EmployeeEvaluations;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;
using MicroERP.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MicroERP.SelfServiceTests;

public sealed class EmployeeEvaluationBulkCreateTests : IDisposable
{
    private readonly ApplicationDbContext _context;

    private readonly FakeCurrentUser _currentUser;

    private readonly CapturingAuditService _audit;

    private readonly StubAttendancePerformanceQueries _attendance;

    private readonly EmployeeEvaluationService _service;

    public EmployeeEvaluationBulkCreateTests()
    {
        var options =
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(
                    $"bulkcreate-evaluation-{Guid.NewGuid()}")
                .Options;

        _currentUser = new FakeCurrentUser
        {
            UserId = "bulk-eval-user",
            UserName = "bulk-eval-user",
            IsAuthenticated = true,
        };

        _context = new ApplicationDbContext(options, _currentUser);

        _audit = new CapturingAuditService();

        _attendance = new StubAttendancePerformanceQueries();

        _context.Users.Add(
            new ApplicationUser
            {
                Id = "bulk-eval-user",
                UserName = "bulk-eval-user",
                FullName = "Bulk Evaluator",
            });

        _context.SaveChanges();

        var mapper =
            new MapperConfiguration(
                    cfg =>
                        cfg.AddProfile<EmployeeEvaluationProfile>())
                .CreateMapper();

        _service = new EmployeeEvaluationService(
            _context,
            _audit,
            mapper,
            _currentUser,
            _attendance,
            new EvaluationCalculationService(),
            new NoOpNotificationService());
    }

    public void Dispose()
    {
        _context.Dispose();
    }


    // =========================================================
    // Multi-employee happy path
    // =========================================================

    [Fact]
    public async Task
        BulkCreate_TwoEmployees_BothCreatedWithItemsTotalScoreAndFinalRate()
    {
        var period = AddPeriod();

        var template = AddTemplate(
            new CriterionSpec(
                "Quality",
                MaxScore: 100m,
                Weight: 100m,
                EvaluationCriterionSource.Manual));

        var quality = Criterion(template, "Quality");

        var alice = AddEmployee(
            "bulk-user-alice",
            "Alice Ahmed",
            "Engineering");

        var omar = AddEmployee(
            "bulk-user-omar",
            "Omar Ali",
            "Sales");

        var dto = new BulkCreateEmployeeEvaluationDto
        {
            PeriodId = period.Id,
            TemplateId = template.Id,
            Employees = new List<BulkCreateEmployeeEvaluationEmployeeDto>
            {
                new()
                {
                    EmployeeId = alice.Id,
                    Items = Items((quality.Id, 85m)),
                },
                new()
                {
                    EmployeeId = omar.Id,
                    Items = Items((quality.Id, 65m)),
                },
            },
        };

        var result = await _service.BulkCreateAsync(dto);

        Assert.True(result.Success, result.Message);

        var data = result.Data!;

        Assert.Equal(2, data.TotalRequested);
        Assert.Equal(2, data.CreatedCount);
        Assert.Equal(0, data.SkippedCount);
        Assert.Equal(2, data.Created.Count);
        Assert.Empty(data.Skipped);

        Assert.All(data.Created, x => Assert.NotNull(x.EvaluationId));

        Assert.Contains(
            data.Created,
            x =>
                x.EmployeeId == alice.Id &&
                x.EmployeeName == "Alice Ahmed");

        Assert.Contains(
            data.Created,
            x =>
                x.EmployeeId == omar.Id &&
                x.EmployeeName == "Omar Ali");

        _context.ChangeTracker.Clear();

        var persisted =
            await _context.EmployeeEvaluations
                .AsNoTracking()
                .Include(x => x.Items)
                .ToListAsync();

        Assert.Equal(2, persisted.Count);

        var aliceEvaluation =
            persisted.Single(x => x.EmployeeId == alice.Id);

        Assert.Equal(85m, aliceEvaluation.TotalScore);
        Assert.Equal(FinalRate.VeryGood, aliceEvaluation.FinalRate);
        Assert.Equal(
            EmployeeEvaluationStatus.Draft,
            aliceEvaluation.Status);
        Assert.Equal("bulk-eval-user", aliceEvaluation.EvaluatorId);

        var aliceItem = Assert.Single(aliceEvaluation.Items);

        Assert.Equal(quality.Id, aliceItem.CriterionId);
        Assert.Equal(85m, aliceItem.Score);
        Assert.False(string.IsNullOrWhiteSpace(aliceItem.Notes));

        var omarEvaluation =
            persisted.Single(x => x.EmployeeId == omar.Id);

        Assert.Equal(65m, omarEvaluation.TotalScore);
        Assert.Equal(FinalRate.Acceptable, omarEvaluation.FinalRate);

        var auditCall = Assert.Single(_audit.Calls);

        Assert.Equal("BulkCreate", auditCall.Action);
        Assert.Equal("EmployeeEvaluation", auditCall.EntityName);
    }


    // =========================================================
    // Whole-request atomicity: invalid entry fails everything
    // =========================================================

    [Fact]
    public async Task
        BulkCreate_SecondEmployeeMissingScore_FailsWholeRequest_NothingPersisted()
    {
        var period = AddPeriod();

        var template = AddTemplate(
            new CriterionSpec(
                "Quality",
                MaxScore: 100m,
                Weight: 100m,
                EvaluationCriterionSource.Manual),
            new CriterionSpec(
                "Completion",
                MaxScore: 100m,
                Weight: 100m,
                EvaluationCriterionSource.Manual));

        var quality = Criterion(template, "Quality");

        var alice = AddEmployee(
            "bulk-user-alice",
            "Alice Ahmed",
            "Engineering");

        var omar = AddEmployee(
            "bulk-user-omar",
            "Omar Ali",
            "Sales");

        var dto = new BulkCreateEmployeeEvaluationDto
        {
            PeriodId = period.Id,
            TemplateId = template.Id,
            Employees = new List<BulkCreateEmployeeEvaluationEmployeeDto>
            {
                new()
                {
                    EmployeeId = alice.Id,
                    Items = Items(
                        (quality.Id, 85m),
                        (Criterion(template, "Completion").Id, 90m)),
                },
                new()
                {
                    EmployeeId = omar.Id,
                    Items = Items((quality.Id, 65m)),
                },
            },
        };

        var result = await _service.BulkCreateAsync(dto);

        Assert.False(result.Success);

        Assert.Contains("missing score for criterion", result.Message);
        Assert.Contains("Omar Ali", result.Message);

        Assert.Empty(await _context.EmployeeEvaluations.ToListAsync());
    }


    // =========================================================
    // Score 0 is a valid score
    // =========================================================

    [Fact]
    public async Task BulkCreate_ZeroScore_IsAcceptedAndPersisted()
    {
        var period = AddPeriod();

        var template = AddTemplate(
            new CriterionSpec(
                "Quality",
                MaxScore: 100m,
                Weight: 100m,
                EvaluationCriterionSource.Manual));

        var quality = Criterion(template, "Quality");

        var alice = AddEmployee(
            "bulk-user-alice",
            "Alice Ahmed",
            "Engineering");

        var dto = new BulkCreateEmployeeEvaluationDto
        {
            PeriodId = period.Id,
            TemplateId = template.Id,
            Employees = new List<BulkCreateEmployeeEvaluationEmployeeDto>
            {
                new()
                {
                    EmployeeId = alice.Id,
                    Items = Items((quality.Id, 0m)),
                },
            },
        };

        var result = await _service.BulkCreateAsync(dto);

        Assert.True(result.Success, result.Message);
        Assert.Equal(1, result.Data!.CreatedCount);

        _context.ChangeTracker.Clear();

        var persisted =
            await _context.EmployeeEvaluations
                .AsNoTracking()
                .Include(x => x.Items)
                .SingleAsync();

        var item = Assert.Single(persisted.Items);

        Assert.Equal(0m, item.Score);
        Assert.Equal(0m, persisted.TotalScore);
        Assert.Equal(FinalRate.Poor, persisted.FinalRate);
    }


    // =========================================================
    // Score range validation
    // =========================================================

    [Fact]
    public async Task BulkCreate_ScoreAboveMaxScore_FailsNothingPersisted()
    {
        var period = AddPeriod();

        var template = AddTemplate(
            new CriterionSpec(
                "Quality",
                MaxScore: 100m,
                Weight: 100m,
                EvaluationCriterionSource.Manual));

        var quality = Criterion(template, "Quality");

        var alice = AddEmployee(
            "bulk-user-alice",
            "Alice Ahmed",
            "Engineering");

        var dto = new BulkCreateEmployeeEvaluationDto
        {
            PeriodId = period.Id,
            TemplateId = template.Id,
            Employees = new List<BulkCreateEmployeeEvaluationEmployeeDto>
            {
                new()
                {
                    EmployeeId = alice.Id,
                    Items = Items((quality.Id, 101m)),
                },
            },
        };

        var result = await _service.BulkCreateAsync(dto);

        Assert.False(result.Success);
        Assert.Contains("cannot exceed 100", result.Message);
        Assert.Contains("Alice Ahmed", result.Message);

        Assert.Empty(await _context.EmployeeEvaluations.ToListAsync());
    }

    [Fact]
    public async Task BulkCreate_NegativeScore_FailsNothingPersisted()
    {
        var period = AddPeriod();

        var template = AddTemplate(
            new CriterionSpec(
                "Quality",
                MaxScore: 100m,
                Weight: 100m,
                EvaluationCriterionSource.Manual));

        var quality = Criterion(template, "Quality");

        var alice = AddEmployee(
            "bulk-user-alice",
            "Alice Ahmed",
            "Engineering");

        var dto = new BulkCreateEmployeeEvaluationDto
        {
            PeriodId = period.Id,
            TemplateId = template.Id,
            Employees = new List<BulkCreateEmployeeEvaluationEmployeeDto>
            {
                new()
                {
                    EmployeeId = alice.Id,
                    Items = Items((quality.Id, -5m)),
                },
            },
        };

        var result = await _service.BulkCreateAsync(dto);

        Assert.False(result.Success);
        Assert.Contains("cannot be negative", result.Message);
        Assert.Contains("Alice Ahmed", result.Message);

        Assert.Empty(await _context.EmployeeEvaluations.ToListAsync());
    }


    // =========================================================
    // Criterion set must match the server-derived Manual set
    // =========================================================

    [Fact]
    public async Task BulkCreate_UnknownCriterion_FailsWholeRequest()
    {
        var period = AddPeriod();

        var template = AddTemplate(
            new CriterionSpec(
                "Quality",
                MaxScore: 100m,
                Weight: 100m,
                EvaluationCriterionSource.Manual));

        var quality = Criterion(template, "Quality");

        var alice = AddEmployee(
            "bulk-user-alice",
            "Alice Ahmed",
            "Engineering");

        var dto = new BulkCreateEmployeeEvaluationDto
        {
            PeriodId = period.Id,
            TemplateId = template.Id,
            Employees = new List<BulkCreateEmployeeEvaluationEmployeeDto>
            {
                new()
                {
                    EmployeeId = alice.Id,
                    Items = Items(
                        (quality.Id, 85m),
                        (999999, 10m)),
                },
            },
        };

        var result = await _service.BulkCreateAsync(dto);

        Assert.False(result.Success);
        Assert.Contains(
            "does not belong to the selected template",
            result.Message);
        Assert.Contains("Alice Ahmed", result.Message);

        Assert.Empty(await _context.EmployeeEvaluations.ToListAsync());
    }

    [Fact]
    public async Task BulkCreate_DuplicateCriterion_FailsWholeRequest()
    {
        var period = AddPeriod();

        var template = AddTemplate(
            new CriterionSpec(
                "Quality",
                MaxScore: 100m,
                Weight: 100m,
                EvaluationCriterionSource.Manual));

        var quality = Criterion(template, "Quality");

        var alice = AddEmployee(
            "bulk-user-alice",
            "Alice Ahmed",
            "Engineering");

        var dto = new BulkCreateEmployeeEvaluationDto
        {
            PeriodId = period.Id,
            TemplateId = template.Id,
            Employees = new List<BulkCreateEmployeeEvaluationEmployeeDto>
            {
                new()
                {
                    EmployeeId = alice.Id,
                    Items = Items(
                        (quality.Id, 85m),
                        (quality.Id, 90m)),
                },
            },
        };

        var result = await _service.BulkCreateAsync(dto);

        Assert.False(result.Success);
        Assert.Contains(
            "cannot be added more than once",
            result.Message);
        Assert.Contains("Alice Ahmed", result.Message);

        Assert.Empty(await _context.EmployeeEvaluations.ToListAsync());
    }

    [Fact]
    public async Task BulkCreate_AutomaticCriterionSubmitted_FailsWholeRequest()
    {
        var period = AddPeriod();

        var template = AddTemplate(
            new CriterionSpec(
                "Quality",
                MaxScore: 100m,
                Weight: 100m,
                EvaluationCriterionSource.Manual),
            new CriterionSpec(
                "Attendance",
                MaxScore: 100m,
                Weight: 100m,
                EvaluationCriterionSource.AttendancePerformance));

        var quality = Criterion(template, "Quality");
        var attendance = Criterion(template, "Attendance");

        var alice = AddEmployee(
            "bulk-user-alice",
            "Alice Ahmed",
            "Engineering");

        var dto = new BulkCreateEmployeeEvaluationDto
        {
            PeriodId = period.Id,
            TemplateId = template.Id,
            Employees = new List<BulkCreateEmployeeEvaluationEmployeeDto>
            {
                new()
                {
                    EmployeeId = alice.Id,
                    Items = Items(
                        (quality.Id, 85m),
                        (attendance.Id, 70m)),
                },
            },
        };

        var result = await _service.BulkCreateAsync(dto);

        Assert.False(result.Success);
        Assert.Contains(
            "is calculated automatically",
            result.Message);
        Assert.Contains("Alice Ahmed", result.Message);

        Assert.Empty(await _context.EmployeeEvaluations.ToListAsync());
    }


    // =========================================================
    // Duplicate-in-period skip (existing bulk convention)
    // =========================================================

    [Fact]
    public async Task
        BulkCreate_ExistingEvaluation_SkippedAndOtherEmployeeCreated()
    {
        var period = AddPeriod();

        var template = AddTemplate(
            new CriterionSpec(
                "Quality",
                MaxScore: 100m,
                Weight: 100m,
                EvaluationCriterionSource.Manual));

        var quality = Criterion(template, "Quality");

        var alice = AddEmployee(
            "bulk-user-alice",
            "Alice Ahmed",
            "Engineering");

        var omar = AddEmployee(
            "bulk-user-omar",
            "Omar Ali",
            "Sales");

        AddExistingEvaluation(alice, period, template, quality);

        var dto = new BulkCreateEmployeeEvaluationDto
        {
            PeriodId = period.Id,
            TemplateId = template.Id,
            Employees = new List<BulkCreateEmployeeEvaluationEmployeeDto>
            {
                new()
                {
                    EmployeeId = alice.Id,
                    Items = Items((quality.Id, 85m)),
                },
                new()
                {
                    EmployeeId = omar.Id,
                    Items = Items((quality.Id, 65m)),
                },
            },
        };

        var result = await _service.BulkCreateAsync(dto);

        Assert.True(result.Success, result.Message);

        var data = result.Data!;

        Assert.Equal(2, data.TotalRequested);
        Assert.Equal(1, data.CreatedCount);
        Assert.Equal(1, data.SkippedCount);

        var skipped = Assert.Single(data.Skipped);

        Assert.Equal(alice.Id, skipped.EmployeeId);
        Assert.Equal("Alice Ahmed", skipped.EmployeeName);
        Assert.Equal(
            "An evaluation already exists for this employee in this period.",
            skipped.Reason);

        _context.ChangeTracker.Clear();

        Assert.Equal(
            2,
            await _context.EmployeeEvaluations.CountAsync());
    }


    // =========================================================
    // Missing evaluator
    // =========================================================

    [Fact]
    public async Task BulkCreate_MissingEvaluator_Fails()
    {
        var period = AddPeriod();

        var template = AddTemplate(
            new CriterionSpec(
                "Quality",
                MaxScore: 100m,
                Weight: 100m,
                EvaluationCriterionSource.Manual));

        var quality = Criterion(template, "Quality");

        var alice = AddEmployee(
            "bulk-user-alice",
            "Alice Ahmed",
            "Engineering");

        _currentUser.UserId = null;

        var dto = new BulkCreateEmployeeEvaluationDto
        {
            PeriodId = period.Id,
            TemplateId = template.Id,
            Employees = new List<BulkCreateEmployeeEvaluationEmployeeDto>
            {
                new()
                {
                    EmployeeId = alice.Id,
                    Items = Items((quality.Id, 85m)),
                },
            },
        };

        var result = await _service.BulkCreateAsync(dto);

        Assert.False(result.Success);
        Assert.Equal(
            "Authenticated evaluator not found.",
            result.Message);

        Assert.Empty(await _context.EmployeeEvaluations.ToListAsync());
    }


    // =========================================================
    // Duplicate employee entries are deduplicated (first wins)
    // =========================================================

    [Fact]
    public async Task
        BulkCreate_DuplicateEmployeeEntries_DeduplicatedFirstEntryWins()
    {
        var period = AddPeriod();

        var template = AddTemplate(
            new CriterionSpec(
                "Quality",
                MaxScore: 100m,
                Weight: 100m,
                EvaluationCriterionSource.Manual));

        var quality = Criterion(template, "Quality");

        var alice = AddEmployee(
            "bulk-user-alice",
            "Alice Ahmed",
            "Engineering");

        var dto = new BulkCreateEmployeeEvaluationDto
        {
            PeriodId = period.Id,
            TemplateId = template.Id,
            Employees = new List<BulkCreateEmployeeEvaluationEmployeeDto>
            {
                new()
                {
                    EmployeeId = alice.Id,
                    Items = Items((quality.Id, 85m)),
                },
                new()
                {
                    EmployeeId = alice.Id,
                    Items = Items((quality.Id, 30m)),
                },
            },
        };

        var result = await _service.BulkCreateAsync(dto);

        Assert.True(result.Success, result.Message);

        var data = result.Data!;

        Assert.Equal(1, data.TotalRequested);
        Assert.Equal(1, data.CreatedCount);

        _context.ChangeTracker.Clear();

        var persisted =
            await _context.EmployeeEvaluations
                .AsNoTracking()
                .Include(x => x.Items)
                .SingleAsync();

        Assert.Equal(85m, Assert.Single(persisted.Items).Score);
    }


    // =========================================================
    // AttendancePerformance criteria: server-side calculation
    // =========================================================

    [Fact]
    public async Task
        BulkCreate_AttendanceCriterion_AutoPopulated_AndTotalScoreIncludesIt()
    {
        var period = AddPeriod();

        var template = AddTemplate(
            new CriterionSpec(
                "Quality",
                MaxScore: 100m,
                Weight: 100m,
                EvaluationCriterionSource.Manual),
            new CriterionSpec(
                "Attendance",
                MaxScore: 100m,
                Weight: 100m,
                EvaluationCriterionSource.AttendancePerformance));

        var quality = Criterion(template, "Quality");
        var attendance = Criterion(template, "Attendance");

        var alice = AddEmployee(
            "bulk-user-alice",
            "Alice Ahmed",
            "Engineering");

        _attendance.AttendanceScore = 70;

        var dto = new BulkCreateEmployeeEvaluationDto
        {
            PeriodId = period.Id,
            TemplateId = template.Id,
            Employees = new List<BulkCreateEmployeeEvaluationEmployeeDto>
            {
                new()
                {
                    EmployeeId = alice.Id,
                    Items = Items((quality.Id, 30m)),
                },
            },
        };

        var result = await _service.BulkCreateAsync(dto);

        Assert.True(result.Success, result.Message);
        Assert.Equal(1, result.Data!.CreatedCount);

        Assert.Equal(alice.Id, _attendance.LastEmployeeId);
        Assert.Equal(period.StartDate.Year, _attendance.LastYear);
        Assert.Equal(period.StartDate.Month, _attendance.LastMonth);

        _context.ChangeTracker.Clear();

        var persisted =
            await _context.EmployeeEvaluations
                .AsNoTracking()
                .Include(x => x.Items)
                .SingleAsync();

        Assert.Equal(2, persisted.Items.Count);

        var manualItem =
            persisted.Items.Single(x => x.CriterionId == quality.Id);

        Assert.Equal(30m, manualItem.Score);

        var automaticItem =
            persisted.Items.Single(
                x => x.CriterionId == attendance.Id);

        Assert.Equal(70m, automaticItem.Score);
        Assert.Equal(100m, persisted.TotalScore);
        Assert.Equal(FinalRate.Excellent, persisted.FinalRate);
    }

    [Fact]
    public async Task
        BulkCreate_AttendanceQueryFails_EmployeeSkippedWithReason_NothingPersisted()
    {
        var period = AddPeriod();

        var template = AddTemplate(
            new CriterionSpec(
                "Quality",
                MaxScore: 100m,
                Weight: 100m,
                EvaluationCriterionSource.Manual),
            new CriterionSpec(
                "Attendance",
                MaxScore: 100m,
                Weight: 100m,
                EvaluationCriterionSource.AttendancePerformance));

        var quality = Criterion(template, "Quality");

        var alice = AddEmployee(
            "bulk-user-alice",
            "Alice Ahmed",
            "Engineering");

        _attendance.Succeeds = false;
        _attendance.FailureMessage =
            "Attendance performance not found.";

        var dto = new BulkCreateEmployeeEvaluationDto
        {
            PeriodId = period.Id,
            TemplateId = template.Id,
            Employees = new List<BulkCreateEmployeeEvaluationEmployeeDto>
            {
                new()
                {
                    EmployeeId = alice.Id,
                    Items = Items((quality.Id, 30m)),
                },
            },
        };

        var result = await _service.BulkCreateAsync(dto);

        Assert.True(result.Success, result.Message);

        var data = result.Data!;

        Assert.Equal(0, data.CreatedCount);
        Assert.Equal(1, data.SkippedCount);

        var skipped = Assert.Single(data.Skipped);

        Assert.Equal(alice.Id, skipped.EmployeeId);
        Assert.Equal(
            "Attendance performance not found.",
            skipped.Reason);

        Assert.Empty(await _context.EmployeeEvaluations.ToListAsync());
    }

    [Fact]
    public async Task
        BulkCreate_AttendanceOnlyTemplate_EmptyItemsAccepted()
    {
        var period = AddPeriod();

        var template = AddTemplate(
            new CriterionSpec(
                "Attendance",
                MaxScore: 100m,
                Weight: 100m,
                EvaluationCriterionSource.AttendancePerformance));

        var attendance = Criterion(template, "Attendance");

        var alice = AddEmployee(
            "bulk-user-alice",
            "Alice Ahmed",
            "Engineering");

        _attendance.AttendanceScore = 70;

        var dto = new BulkCreateEmployeeEvaluationDto
        {
            PeriodId = period.Id,
            TemplateId = template.Id,
            Employees = new List<BulkCreateEmployeeEvaluationEmployeeDto>
            {
                new()
                {
                    EmployeeId = alice.Id,
                    Items = new List<CreateEmployeeEvaluationItemDto>(),
                },
            },
        };

        var result = await _service.BulkCreateAsync(dto);

        Assert.True(result.Success, result.Message);
        Assert.Equal(1, result.Data!.CreatedCount);

        _context.ChangeTracker.Clear();

        var persisted =
            await _context.EmployeeEvaluations
                .AsNoTracking()
                .Include(x => x.Items)
                .SingleAsync();

        var item = Assert.Single(persisted.Items);

        Assert.Equal(attendance.Id, item.CriterionId);
        Assert.Equal(70m, item.Score);
        Assert.Equal(70m, persisted.TotalScore);
    }


    // =========================================================
    // Single-create flow regression
    // =========================================================

    [Fact]
    public async Task
        SingleCreate_StillCreatesEvaluationWithMappedDto()
    {
        var period = AddPeriod();

        var template = AddTemplate(
            new CriterionSpec(
                "Quality",
                MaxScore: 100m,
                Weight: 100m,
                EvaluationCriterionSource.Manual));

        var quality = Criterion(template, "Quality");

        var alice = AddEmployee(
            "bulk-user-alice",
            "Alice Ahmed",
            "Engineering");

        var dto = new CreateEmployeeEvaluationDto
        {
            EmployeeId = alice.Id,
            PeriodId = period.Id,
            TemplateId = template.Id,
            Items = Items((quality.Id, 80m)),
        };

        var result = await _service.CreateAsync(dto);

        Assert.True(result.Success, result.Message);

        var data = result.Data!;

        Assert.Equal(alice.Id, data.EmployeeId);
        Assert.Equal("Alice Ahmed", data.EmployeeName);
        Assert.Equal("Engineering", data.DepartmentName);
        Assert.Equal(0m, data.TotalScore);
        Assert.Equal(
            EmployeeEvaluationStatus.Draft,
            data.Status);

        var item = Assert.Single(data.Items);

        Assert.Equal(quality.Id, item.CriterionId);
        Assert.Equal(80m, item.Score);

        _context.ChangeTracker.Clear();

        var persisted =
            await _context.EmployeeEvaluations
                .AsNoTracking()
                .Include(x => x.Items)
                .SingleAsync();

        Assert.Equal(80m, Assert.Single(persisted.Items).Score);
    }


    // =========================================================
    // Validator structure
    // =========================================================

    [Fact]
    public void Validator_EnforcesEmployeesAndItemStructure()
    {
        var validator = new BulkCreateEmployeeEvaluationDtoValidator();

        var emptyEmployees = new BulkCreateEmployeeEvaluationDto
        {
            PeriodId = 1,
            TemplateId = 1,
            Employees = new List<BulkCreateEmployeeEvaluationEmployeeDto>(),
        };

        var emptyResult = validator.Validate(emptyEmployees);

        Assert.False(emptyResult.IsValid);
        Assert.Contains(
            emptyResult.Errors,
            x =>
                x.ErrorMessage ==
                "At least one employee is required.");

        var invalidEmployeeId = new BulkCreateEmployeeEvaluationDto
        {
            PeriodId = 1,
            TemplateId = 1,
            Employees = new List<BulkCreateEmployeeEvaluationEmployeeDto>
            {
                new()
                {
                    EmployeeId = 0,
                    Items = new List<CreateEmployeeEvaluationItemDto>(),
                },
            },
        };

        var employeeIdResult = validator.Validate(invalidEmployeeId);

        Assert.False(employeeIdResult.IsValid);
        Assert.Contains(
            employeeIdResult.Errors,
            x => x.ErrorMessage == "Invalid employee ID.");

        var negativeScore = new BulkCreateEmployeeEvaluationDto
        {
            PeriodId = 1,
            TemplateId = 1,
            Employees = new List<BulkCreateEmployeeEvaluationEmployeeDto>
            {
                new()
                {
                    EmployeeId = 1,
                    Items = Items((1, -1m)),
                },
            },
        };

        var scoreResult = validator.Validate(negativeScore);

        Assert.False(scoreResult.IsValid);
        Assert.Contains(
            scoreResult.Errors,
            x => x.ErrorMessage == "Score cannot be negative.");

        var valid = new BulkCreateEmployeeEvaluationDto
        {
            PeriodId = 1,
            TemplateId = 1,
            Employees = new List<BulkCreateEmployeeEvaluationEmployeeDto>
            {
                new()
                {
                    EmployeeId = 1,
                    Items = Items((1, 50m)),
                },
            },
        };

        Assert.True(validator.Validate(valid).IsValid);
    }


    // =========================================================
    // Helpers
    // =========================================================

    private sealed record CriterionSpec(
        string Name,
        decimal MaxScore,
        decimal Weight,
        EvaluationCriterionSource Source);

    private ApplicationUser AddUser(
        string userId,
        string fullName)
    {
        var user = new ApplicationUser
        {
            Id = userId,
            UserName = userId,
            FullName = fullName,
        };

        _context.Users.Add(user);
        _context.SaveChanges();

        return user;
    }

    private Employee AddEmployee(
        string userId,
        string fullName,
        string departmentName)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];

        var department = new Department
        {
            Code = "D" + suffix,
            NameAr = "Department " + suffix,
            NameEn = departmentName,
        };

        var user = AddUser(userId, fullName);

        var employee = new Employee
        {
            Phone = "0500000000",
            Salary = 10000m,
            HireDate = new DateTime(2024, 1, 1),
            UserId = userId,
            User = user,
            Department = department,
        };

        _context.Employees.Add(employee);
        _context.SaveChanges();

        return employee;
    }

    private EvaluationPeriod AddPeriod(
        EvaluationPeriodStatus status =
            EvaluationPeriodStatus.Open)
    {
        var period = new EvaluationPeriod
        {
            Name = "Period " + Guid.NewGuid().ToString("N")[..8],
            StartDate = new DateOnly(2026, 1, 1),
            EndDate = new DateOnly(2026, 1, 31),
            Status = status,
        };

        _context.EvaluationPeriods.Add(period);
        _context.SaveChanges();

        return period;
    }

    private EvaluationTemplate AddTemplate(
        params CriterionSpec[] specs)
    {
        var template = new EvaluationTemplate
        {
            Name = "Template " + Guid.NewGuid().ToString("N")[..8],
            IsActive = true,
        };

        var sortOrder = 1;

        foreach (var spec in specs)
        {
            template.Criteria.Add(
                new EvaluationCriterion
                {
                    Name = spec.Name,
                    MaxScore = spec.MaxScore,
                    Weight = spec.Weight,
                    SortOrder = sortOrder++,
                    Source = spec.Source,
                    Template = template,
                });
        }

        _context.EvaluationTemplates.Add(template);
        _context.SaveChanges();

        return template;
    }

    private static EvaluationCriterion Criterion(
        EvaluationTemplate template,
        string name) =>
        template.Criteria.Single(x => x.Name == name);

    private void AddExistingEvaluation(
        Employee employee,
        EvaluationPeriod period,
        EvaluationTemplate template,
        EvaluationCriterion criterion)
    {
        var evaluation = new EmployeeEvaluation
        {
            EmployeeId = employee.Id,
            EvaluatorId = "bulk-eval-user",
            PeriodId = period.Id,
            TemplateId = template.Id,
            TotalScore = 0m,
            FinalRate = FinalRate.Poor,
            Status = EmployeeEvaluationStatus.Draft,
        };

        evaluation.Items.Add(
            new EmployeeEvaluationItem
            {
                CriterionId = criterion.Id,
                Score = 80m,
                Notes = "Seeded score.",
            });

        _context.EmployeeEvaluations.Add(evaluation);
        _context.SaveChanges();
    }

    private static List<CreateEmployeeEvaluationItemDto> Items(
        params (int CriterionId, decimal Score)[] items) =>
        items
            .Select(
                x =>
                    new CreateEmployeeEvaluationItemDto
                    {
                        CriterionId = x.CriterionId,
                        Score = x.Score,
                    })
            .ToList();
}

internal sealed class StubAttendancePerformanceQueries
    : IAttendancePerformanceQueries
{
    public bool Succeeds { get; set; } = true;

    public int AttendanceScore { get; set; }

    public string FailureMessage { get; set; } =
        "Attendance performance not found.";

    public int? LastEmployeeId { get; private set; }

    public int? LastYear { get; private set; }

    public int? LastMonth { get; private set; }

    public Task<Result<AttendancePerformanceDto>>
        GetByEmployeeAndMonthAsync(
            int employeeId,
            int year,
            int month,
            CancellationToken cancellationToken = default)
    {
        LastEmployeeId = employeeId;
        LastYear = year;
        LastMonth = month;

        if (!Succeeds)
        {
            return Task.FromResult(
                Result<AttendancePerformanceDto>.Failure(
                    FailureMessage));
        }

        return Task.FromResult(
            Result<AttendancePerformanceDto>.Succeeded(
                new AttendancePerformanceDto
                {
                    EmployeeId = employeeId,
                    Year = year,
                    Month = month,
                    AttendanceScore = AttendanceScore,
                }));
    }

    public Task<Result<List<AttendancePerformanceDto>>>
        GetEmployeeHistoryAsync(
            int employeeId,
            CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<Result<PagedResult<AttendancePerformanceDto>>>
        GetPagedAsync(
            AttendancePerformanceFilterDto filter,
            PagedRequest request,
            CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<Result<AttendancePerformanceDashboardDto>>
        GetDashboardAsync(
            int year,
            int month,
            CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<Result<List<TopPerformanceEmployeeDto>>>
        GetTopEmployeesAsync(
            int year,
            int month,
            int top = 10,
            CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<Result<List<TopPerformanceEmployeeDto>>>
        GetLowestEmployeesAsync(
            int year,
            int month,
            int top = 10,
            CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<Result<AttendancePerformanceStatisticsDto>>
        GetMonthlyStatisticsAsync(
            int year,
            int month,
            CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<Result<List<AttendancePerformanceSummaryDto>>>
        GetEmployeePerformanceSummaryAsync(
            int year,
            int month,
            CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<Result<List<DepartmentPerformanceSummaryDto>>>
        GetDepartmentPerformanceSummaryAsync(
            int year,
            int month,
            CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}

internal sealed class NoOpNotificationService : INotificationService
{
    public Task<Result<NotificationDto>> CreateAsync(
        CreateNotificationDto dto,
        CancellationToken ct = default) =>
        Task.FromResult(Result<NotificationDto>.Failure("noop"));

    public Task<Result> MarkAsReadAsync(
        int notificationId,
        CancellationToken ct = default) =>
        Task.FromResult(Result.Succeeded());

    public Task<Result> MarkAllAsReadAsync(
        CancellationToken ct = default) =>
        Task.FromResult(Result.Succeeded());
}
