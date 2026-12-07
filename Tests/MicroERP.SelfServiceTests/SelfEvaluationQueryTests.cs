using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs.Dashboard;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.Interfaces;
using MicroERP.Application.Features.EmployeeEvaluations;
using MicroERP.Application.Features.EmployeeEvaluations.Services;
using MicroERP.Domin.Entities.EmployeeEvaluations;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;
using MicroERP.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MicroERP.SelfServiceTests;

// Self-evaluation query facts run against the EF InMemory provider with a
// unique database name per test class instance: no shared database, no
// migrations, no schema. GetMySelfEvaluationAsync / UpdateSelfEvaluationAsync /
// SubmitSelfEvaluationAsync / CreateSelfEvaluationAsync only use
// SaveChangesAsync (no transactions, no ExecuteUpdate), which the InMemory
// provider supports.
public sealed class SelfEvaluationQueryTests : IDisposable
{
    private readonly ApplicationDbContext _context;

    private readonly FakeCurrentUser _currentUser;

    private readonly CapturingAuditService _audit;

    private readonly EmployeeSelfEvaluationService _service;

    public SelfEvaluationQueryTests()
    {
        var options =
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(
                    $"selfservice-selfeval-{Guid.NewGuid()}")
                .Options;

        _currentUser = new FakeCurrentUser
        {
            UserId = "selfeval-current-user",
            UserName = "selfeval-current-user",
            IsAuthenticated = true,
        };

        _context = new ApplicationDbContext(options, _currentUser);

        _audit = new CapturingAuditService();

        _service = new EmployeeSelfEvaluationService(
            _context,
            new EvaluationCalculationService(),
            _audit,
            new UnusedAttendancePerformanceQueries(),
            _currentUser);
    }

    public void Dispose()
    {
        _context.Dispose();
    }


    // =========================================================
    // Detail: evaluatee isolation + Department mapping
    // =========================================================

    [Fact]
    public async Task
        GetMySelfEvaluation_ReturnsEvaluateeRow_AndMapsDepartment()
    {
        var evaluator = AddUser("selfeval-admin", "Admin Reviewer");

        var employee = AddEmployee(
            _currentUser.UserId!,
            "Self Employee",
            "Engineering");

        var period = AddPeriod();

        var (template, criterion) = AddTemplate();

        var evaluation = AddEvaluation(
            employee,
            evaluator.Id,
            period,
            template,
            criterion,
            EmployeeEvaluationStatus.Draft);

        var result =
            await _service.GetMySelfEvaluationAsync(period.Id);

        Assert.True(result.Success, result.Message);

        var dto = result.Data!;

        Assert.Equal(evaluation.Id, dto.Id);
        Assert.Equal(employee.Id, dto.EmployeeId);
        Assert.Equal("Self Employee", dto.EmployeeName);
        Assert.Equal("Admin Reviewer", dto.EvaluatorName);
        Assert.Equal("Engineering", dto.DepartmentName);
    }


    // =========================================================
    // Detail: a row where the current user is only the EVALUATOR
    // of another employee must not be returned
    // =========================================================

    [Fact]
    public async Task
        GetMySelfEvaluation_EvaluatorOnAnotherEmployeeRow_IsNotReturned()
    {
        var own = AddEmployee(
            _currentUser.UserId!,
            "Self Employee",
            "Engineering");

        var other = AddEmployee(
            "selfeval-other-user",
            "Other Employee",
            "Sales");

        var period = AddPeriod();

        var (template, criterion) = AddTemplate();

        // The current user performed this evaluation, but it belongs
        // to a different evaluatee.
        AddEvaluation(
            other,
            _currentUser.UserId!,
            period,
            template,
            criterion,
            EmployeeEvaluationStatus.Draft);

        var ownEvaluation = AddEvaluation(
            own,
            // The evaluator must exist: EmployeeEvaluation.EvaluatorId
            // is a required FK and GetMySelfEvaluationAsync Includes
            // Evaluator.
            AddUser("selfeval-admin", "Admin Reviewer").Id,
            period,
            template,
            criterion,
            EmployeeEvaluationStatus.Draft);

        var result =
            await _service.GetMySelfEvaluationAsync(period.Id);

        Assert.True(result.Success, result.Message);
        Assert.Equal(ownEvaluation.Id, result.Data!.Id);
        Assert.Equal(own.Id, result.Data.EmployeeId);
    }


    // =========================================================
    // Detail: no row for the current employee is a failure,
    // even when the current user is the evaluator elsewhere
    // =========================================================

    [Fact]
    public async Task
        GetMySelfEvaluation_NoRowForCurrentEmployee_ReturnsFailure()
    {
        var other = AddEmployee(
            "selfeval-other-user",
            "Other Employee",
            "Sales");

        var period = AddPeriod();

        var (template, criterion) = AddTemplate();

        AddEvaluation(
            other,
            _currentUser.UserId!,
            period,
            template,
            criterion,
            EmployeeEvaluationStatus.Draft);

        var result =
            await _service.GetMySelfEvaluationAsync(period.Id);

        Assert.False(result.Success);
        Assert.Contains(
            "not found",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
    }


    // =========================================================
    // Update: other employees' evaluations stay unreachable
    // =========================================================

    [Fact]
    public async Task
        Update_EvaluationOfAnotherEmployee_IsRejected()
    {
        AddEmployee(
            _currentUser.UserId!,
            "Self Employee",
            "Engineering");

        var other = AddEmployee(
            "selfeval-other-user",
            "Other Employee",
            "Sales");

        var period = AddPeriod();

        var (template, criterion) = AddTemplate();

        var otherEvaluation = AddEvaluation(
            other,
            "selfeval-admin",
            period,
            template,
            criterion,
            EmployeeEvaluationStatus.Draft);

        var result =
            await _service.UpdateSelfEvaluationAsync(
                otherEvaluation.Id,
                MakeUpdateDto(criterion.Id, 95m));

        Assert.False(result.Success);
        Assert.Contains(
            "not allowed",
            result.Message,
            StringComparison.OrdinalIgnoreCase);

        _context.ChangeTracker.Clear();

        var persisted = await _context.EmployeeEvaluations
            .AsNoTracking()
            .SingleAsync(x => x.Id == otherEvaluation.Id);

        var persistedItem = await _context.EmployeeEvaluationItems
            .AsNoTracking()
            .SingleAsync(
                x => x.EmployeeEvaluationId == otherEvaluation.Id);

        Assert.Equal(80m, persistedItem.Score);
        Assert.Equal(EmployeeEvaluationStatus.Draft, persisted.Status);
    }


    // =========================================================
    // Update: the evaluatee can update their own row even when
    // EvaluatorId belongs to somebody else (admin-created or
    // seeded rows), and the reload maps Department
    // =========================================================

    [Fact]
    public async Task
        Update_OwnEvaluationWithForeignEvaluator_Succeeds()
    {
        var employee = AddEmployee(
            _currentUser.UserId!,
            "Self Employee",
            "Engineering");

        var period = AddPeriod();

        var (template, criterion) = AddTemplate();

        // The evaluator must exist: EmployeeEvaluation.EvaluatorId is a
        // required FK and the reload/query paths Include(Evaluator).
        AddUser("selfeval-admin", "Admin Reviewer");

        var evaluation = AddEvaluation(
            employee,
            "selfeval-admin",
            period,
            template,
            criterion,
            EmployeeEvaluationStatus.Draft);

        var result =
            await _service.UpdateSelfEvaluationAsync(
                evaluation.Id,
                MakeUpdateDto(criterion.Id, 95m));

        Assert.True(result.Success, result.Message);

        var dto = result.Data!;

        Assert.Equal(evaluation.Id, dto.Id);
        Assert.Equal(employee.Id, dto.EmployeeId);
        Assert.Equal("Engineering", dto.DepartmentName);
        Assert.Equal(95m, dto.Items.Single().Score);
    }


    // =========================================================
    // Submit: other employees' evaluations stay unreachable
    // =========================================================

    [Fact]
    public async Task
        Submit_EvaluationOfAnotherEmployee_IsRejected()
    {
        AddEmployee(
            _currentUser.UserId!,
            "Self Employee",
            "Engineering");

        var other = AddEmployee(
            "selfeval-other-user",
            "Other Employee",
            "Sales");

        var period = AddPeriod();

        var (template, criterion) = AddTemplate();

        var otherEvaluation = AddEvaluation(
            other,
            "selfeval-admin",
            period,
            template,
            criterion,
            EmployeeEvaluationStatus.Draft);

        var result =
            await _service.SubmitSelfEvaluationAsync(
                otherEvaluation.Id);

        Assert.False(result.Success);
        Assert.Contains(
            "not allowed",
            result.Message,
            StringComparison.OrdinalIgnoreCase);

        _context.ChangeTracker.Clear();

        var persisted = await _context.EmployeeEvaluations
            .AsNoTracking()
            .SingleAsync(x => x.Id == otherEvaluation.Id);

        Assert.Equal(EmployeeEvaluationStatus.Draft, persisted.Status);
    }


    // =========================================================
    // Submit: the evaluatee can submit their own row even when
    // EvaluatorId belongs to somebody else
    // =========================================================

    [Fact]
    public async Task
        Submit_OwnEvaluationWithForeignEvaluator_Succeeds()
    {
        var employee = AddEmployee(
            _currentUser.UserId!,
            "Self Employee",
            "Engineering");

        var period = AddPeriod();

        var (template, criterion) = AddTemplate();

        var evaluation = AddEvaluation(
            employee,
            "selfeval-admin",
            period,
            template,
            criterion,
            EmployeeEvaluationStatus.Draft);

        var result =
            await _service.SubmitSelfEvaluationAsync(
                evaluation.Id);

        Assert.True(result.Success, result.Message);

        _context.ChangeTracker.Clear();

        var persisted = await _context.EmployeeEvaluations
            .AsNoTracking()
            .SingleAsync(x => x.Id == evaluation.Id);

        Assert.Equal(EmployeeEvaluationStatus.Submitted, persisted.Status);
    }


    // =========================================================
    // Create: the client-sent employeeId is ignored; the row is
    // always created for the current employee (isolation)
    // =========================================================

    [Fact]
    public async Task
        Create_IgnoresClientSentEmployeeId_UsesCurrentEmployee()
    {
        var current = AddEmployee(
            _currentUser.UserId!,
            "Self Employee",
            "Engineering");

        var other = AddEmployee(
            "selfeval-other-user",
            "Other Employee",
            "Sales");

        var period = AddPeriod();

        var (template, criterion) = AddTemplate();

        var dto = new CreateEmployeeEvaluationDto
        {
            EmployeeId = other.Id,
            PeriodId = period.Id,
            TemplateId = template.Id,
            Items = new List<CreateEmployeeEvaluationItemDto>
            {
                new() { CriterionId = criterion.Id, Score = 85m },
            },
        };

        var result =
            await _service.CreateSelfEvaluationAsync(dto);

        Assert.True(result.Success, result.Message);
        Assert.Equal(current.Id, result.Data!.EmployeeId);
        Assert.Equal("Engineering", result.Data.DepartmentName);

        _context.ChangeTracker.Clear();

        var persisted = await _context.EmployeeEvaluations
            .AsNoTracking()
            .SingleAsync(x => x.PeriodId == period.Id);

        Assert.Equal(current.Id, persisted.EmployeeId);
        Assert.Equal(_currentUser.UserId, persisted.EvaluatorId);
    }


    // =========================================================
    // Helpers
    // =========================================================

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

        var user = new ApplicationUser
        {
            Id = userId,
            UserName = userId,
            FullName = fullName,
        };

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

    private (
        EvaluationTemplate Template,
        EvaluationCriterion Criterion) AddTemplate()
    {
        var template = new EvaluationTemplate
        {
            Name = "Template " + Guid.NewGuid().ToString("N")[..8],
            IsActive = true,
        };

        var criterion = new EvaluationCriterion
        {
            Name = "Quality",
            MaxScore = 100m,
            Weight = 1m,
            SortOrder = 1,
            Source = EvaluationCriterionSource.Manual,
            Template = template,
        };

        template.Criteria.Add(criterion);

        _context.EvaluationTemplates.Add(template);
        _context.SaveChanges();

        return (template, criterion);
    }

    private EmployeeEvaluation AddEvaluation(
        Employee employee,
        string evaluatorId,
        EvaluationPeriod period,
        EvaluationTemplate template,
        EvaluationCriterion criterion,
        EmployeeEvaluationStatus status,
        decimal score = 80m)
    {
        var evaluation = new EmployeeEvaluation
        {
            EmployeeId = employee.Id,
            EvaluatorId = evaluatorId,
            PeriodId = period.Id,
            TemplateId = template.Id,
            TotalScore = 0m,
            FinalRate = FinalRate.Poor,
            Status = status,
        };

        evaluation.Items.Add(
            new EmployeeEvaluationItem
            {
                CriterionId = criterion.Id,
                Score = score,
                Notes = "Seeded score.",
            });

        _context.EmployeeEvaluations.Add(evaluation);
        _context.SaveChanges();

        return evaluation;
    }

    private static UpdateEmployeeEvaluationDto MakeUpdateDto(
        int criterionId,
        decimal score)
    {
        return new UpdateEmployeeEvaluationDto
        {
            Items = new List<UpdateEmployeeEvaluationItemDto>
            {
                new()
                {
                    CriterionId = criterionId,
                    Score = score,
                },
            },
        };
    }
}

// Never called by these tests: the self-evaluation paths only hit the
// attendance performance queries when the template contains an
// AttendancePerformance criterion, and these templates are Manual-only.
internal sealed class UnusedAttendancePerformanceQueries
    : IAttendancePerformanceQueries
{
    public Task<Result<AttendancePerformanceDto>>
        GetByEmployeeAndMonthAsync(
            int employeeId,
            int year,
            int month,
            CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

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
