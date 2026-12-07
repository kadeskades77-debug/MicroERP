using MicroERP.Application.Features.EmployeeEvaluations;
using MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto;
using MicroERP.Application.Features.EmployeeEvaluations.Queries;
using MicroERP.Application.Features.EmployeeEvaluations.Services;
using MicroERP.Domin.Entities.EmployeeEvaluations;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;
using MicroERP.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MicroERP.SelfServiceTests;

// =========================================================
// Evaluation Reports - five-status support (D6)
// The report/export status contract now behaves as follows:
//   1. An explicit status selection is honored for ALL five
//      defined statuses on the All Employees and Department
//      report queries AND their Excel exports (query/export
//      parity through the shared BuildBaseQuery row builders)
//   2. An undefined (out-of-range) status value is rejected with
//      "Invalid evaluation status value." instead of silently
//      returning zero rows - on all four report/export contracts
//      AND on the generic paged list (GetPagedAsync), whose
//      contract also exposes a status filter
//   3. No status selected keeps the historical default scope of
//      Submitted|Approved (pinned here so it cannot drift)
//   4. A valid status with zero matches stays an empty SUCCESSFUL
//      page on the report while the Excel export stays a Failure
//      (pre-existing D2/D3 wire contract, asserted as-is)
//   5. The closed-period scope guard still rejects a non-closed
//      scope when a status filter is present
//   6. History and Monthly remain Approved-only by design (their
//      contracts expose no status filter) and statistics keep
//      counting all five statuses with EvaluatedEmployees =
//      Submitted|Approved
// Runs on the EF InMemory provider with a unique database name per
// test instance: no shared database, no migrations, no schema.
// =========================================================
public sealed class EmployeeEvaluationReportStatusFilterTests : IDisposable
{
    private static readonly int PastYear =
        DateTime.Today.Year - 1;

    private const int Month = 3;

    private const string UndefinedStatusMessage =
        "Invalid evaluation status value.";

    private const string EmptyExportMessage =
        "No employee evaluations found for the specified criteria.";

    private const string EmptyDepartmentExportMessage =
        "No department evaluations found for the specified criteria.";

    private const string NotClosedMessage =
        "The requested scope includes an evaluation period that is not closed. Only closed evaluation periods are available for reports.";

    private readonly ApplicationDbContext _context;

    private readonly EmployeeEvaluationQueries _queries;

    private readonly string _evaluatorId;

    public EmployeeEvaluationReportStatusFilterTests()
    {
        var options =
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(
                    $"eval-report-status-{Guid.NewGuid()}")
                .Options;

        _context =
            new ApplicationDbContext(
                options,
                new FakeCurrentUser());

        _queries =
            new EmployeeEvaluationQueries(
                _context,
                new EvaluationCalculationService());

        _evaluatorId =
            AddUser("Status Evaluator");
    }

    public void Dispose()
    {
        _context.Dispose();
    }


    // =========================================================
    // 1. All Employees - each of the five statuses
    // =========================================================

    [Theory]
    [InlineData(EmployeeEvaluationStatus.Draft)]
    [InlineData(EmployeeEvaluationStatus.InProgress)]
    [InlineData(EmployeeEvaluationStatus.Submitted)]
    [InlineData(EmployeeEvaluationStatus.Approved)]
    [InlineData(EmployeeEvaluationStatus.Rejected)]
    public async Task AllEmployeesReport_ReturnsOnlySelectedStatus(
        EmployeeEvaluationStatus status)
    {
        SeedFiveStatusEmployees();

        var result =
            await _queries.GetAllEmployeesReportPagedAsync(
                AllEmployeesFilter(status));

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);
        Assert.Equal(1, result.Data.TotalCount);

        var row = Assert.Single(result.Data.Items);
        Assert.Equal(status, row.Status);
        Assert.Equal(ExpectedNameFor(status), row.EmployeeName);
    }


    // =========================================================
    // 2. All Employees - query/export parity per status
    // =========================================================

    [Theory]
    [InlineData(EmployeeEvaluationStatus.Draft)]
    [InlineData(EmployeeEvaluationStatus.InProgress)]
    [InlineData(EmployeeEvaluationStatus.Submitted)]
    [InlineData(EmployeeEvaluationStatus.Approved)]
    [InlineData(EmployeeEvaluationStatus.Rejected)]
    public async Task AllEmployeesQueryAndExcel_ShareRows_ForEachStatus(
        EmployeeEvaluationStatus status)
    {
        SeedFiveStatusEmployees();

        var screen =
            await _queries.GetAllEmployeesReportPagedAsync(
                AllEmployeesFilter(status));

        Assert.True(screen.Success, screen.Message);
        Assert.NotNull(screen.Data);

        var excel =
            await _queries.GetForExcelAsync(
                AllEmployeesExcelFilter(status));

        Assert.True(excel.Success, excel.Message);
        Assert.NotNull(excel.Data);

        Assert.Equal(screen.Data.TotalCount, excel.Data.Count);

        var screenRow = Assert.Single(screen.Data.Items);
        var excelRow = Assert.Single(excel.Data);

        Assert.Equal(ExpectedNameFor(status), screenRow.EmployeeName);
        Assert.Equal(screenRow.EmployeeName, excelRow.EmployeeName);
        Assert.Equal(screenRow.DepartmentName, excelRow.DepartmentName);
        Assert.Equal(screenRow.PeriodLabel, excelRow.PeriodLabel);
        Assert.Equal(screenRow.TotalScore, excelRow.TotalScore);
        Assert.Equal(screenRow.FinalRate, excelRow.FinalRate);
        Assert.Equal(status, screenRow.Status);
        Assert.Equal(status, excelRow.Status);
    }


    // =========================================================
    // 3. Department - each status, correct rows, parity
    // =========================================================

    [Theory]
    [InlineData(EmployeeEvaluationStatus.Draft)]
    [InlineData(EmployeeEvaluationStatus.InProgress)]
    [InlineData(EmployeeEvaluationStatus.Submitted)]
    [InlineData(EmployeeEvaluationStatus.Approved)]
    [InlineData(EmployeeEvaluationStatus.Rejected)]
    public async Task DepartmentReportAndExcel_ShareRows_ForEachStatus(
        EmployeeEvaluationStatus status)
    {
        var department =
            SeedFiveStatusEmployees();

        var screen =
            await _queries.GetDepartmentReportPagedAsync(
                DepartmentFilter(department.Id, status));

        Assert.True(screen.Success, screen.Message);
        Assert.NotNull(screen.Data);
        Assert.Equal(1, screen.Data.TotalCount);

        var screenRow = Assert.Single(screen.Data.Items);
        Assert.Equal(ExpectedNameFor(status), screenRow.EmployeeName);
        Assert.Equal(status, screenRow.Status);

        var excel =
            await _queries.GetDepartmentForExcelAsync(
                DepartmentExcelFilter(department.Id, status));

        Assert.True(excel.Success, excel.Message);
        Assert.NotNull(excel.Data);

        var excelRow = Assert.Single(excel.Data.Employees);
        Assert.Equal(screenRow.EmployeeName, excelRow.EmployeeName);
        Assert.Equal(screenRow.TotalScore, excelRow.TotalScore);
        Assert.Equal(screenRow.FinalRate, excelRow.FinalRate);
        Assert.Equal(status, excelRow.Status);
    }


    // =========================================================
    // 4. Undefined status values are rejected (4 contracts)
    // =========================================================

    [Fact]
    public async Task UndefinedStatus_IsRejected_ByAllFourStatusContracts()
    {
        SeedFiveStatusEmployees();

        var undefined = (EmployeeEvaluationStatus)99;

        var allEmployeesQuery =
            await _queries.GetAllEmployeesReportPagedAsync(
                AllEmployeesFilter(undefined));

        var allEmployeesExcel =
            await _queries.GetForExcelAsync(
                AllEmployeesExcelFilter(undefined));

        var departmentQuery =
            await _queries.GetDepartmentReportPagedAsync(
                DepartmentFilter(1, undefined));

        var departmentExcel =
            await _queries.GetDepartmentForExcelAsync(
                DepartmentExcelFilter(1, undefined));

        Assert.False(allEmployeesQuery.Success);
        Assert.Equal(UndefinedStatusMessage, allEmployeesQuery.Message);
        Assert.Null(allEmployeesQuery.Data);

        Assert.False(allEmployeesExcel.Success);
        Assert.Equal(UndefinedStatusMessage, allEmployeesExcel.Message);
        Assert.Null(allEmployeesExcel.Data);

        Assert.False(departmentQuery.Success);
        Assert.Equal(UndefinedStatusMessage, departmentQuery.Message);
        Assert.Null(departmentQuery.Data);

        Assert.False(departmentExcel.Success);
        Assert.Equal(UndefinedStatusMessage, departmentExcel.Message);
        Assert.Null(departmentExcel.Data);
    }


    // =========================================================
    // 5. No status selected -> default Submitted|Approved scope
    // =========================================================

    [Fact]
    public async Task NoStatusSelected_KeepsDefaultSubmittedApprovedScope_QueryAndExport()
    {
        SeedFiveStatusEmployees();

        var screen =
            await _queries.GetAllEmployeesReportPagedAsync(
                AllEmployeesFilter(null));

        Assert.True(screen.Success, screen.Message);
        Assert.NotNull(screen.Data);
        Assert.Equal(2, screen.Data.TotalCount);
        Assert.Equal(
            new[] { "Adam Baker", "Zoe Turner" },
            screen.Data.Items
                .Select(x => x.EmployeeName)
                .OrderBy(x => x)
                .ToArray());

        var excel =
            await _queries.GetForExcelAsync(
                AllEmployeesExcelFilter(null));

        Assert.True(excel.Success, excel.Message);
        Assert.NotNull(excel.Data);
        Assert.Equal(2, excel.Data.Count);
        Assert.Equal(
            screen.Data.Items.Select(x => x.EmployeeName).OrderBy(x => x),
            excel.Data.Select(x => x.EmployeeName).OrderBy(x => x));
    }


    // =========================================================
    // 6. Valid status with zero matches (documented asymmetry)
    // =========================================================

    [Fact]
    public async Task SelectedStatusWithoutMatches_ReportIsEmptyPage_ExportFails()
    {
        var department = AddDepartment("Engineering");
        var employee = AddEmployee("Maria Stone", department);
        var period = AddClosedPeriod(PastYear, Month, 1);
        var template = AddTemplate();

        // Only an Approved evaluation exists, the filter asks for Draft
        AddEvaluation(
            employee,
            period,
            template,
            EmployeeEvaluationStatus.Approved,
            85m);

        var screen =
            await _queries.GetAllEmployeesReportPagedAsync(
                AllEmployeesFilter(EmployeeEvaluationStatus.Draft));

        Assert.True(screen.Success, screen.Message);
        Assert.NotNull(screen.Data);
        Assert.Empty(screen.Data.Items);
        Assert.Equal(0, screen.Data.TotalCount);

        var excel =
            await _queries.GetForExcelAsync(
                AllEmployeesExcelFilter(EmployeeEvaluationStatus.Draft));

        // Pre-existing D3 contract: the export reports an empty result
        // set as a Failure with a meaningful message (the controller
        // turns it into a BadRequest + frontend snackbar), while the
        // report stays a successful empty page. Asserted as-is.
        Assert.False(excel.Success);
        Assert.Equal(EmptyExportMessage, excel.Message);
        Assert.Null(excel.Data);

        var departmentScreen =
            await _queries.GetDepartmentReportPagedAsync(
                DepartmentFilter(department.Id, EmployeeEvaluationStatus.Draft));

        Assert.True(departmentScreen.Success, departmentScreen.Message);
        Assert.NotNull(departmentScreen.Data);
        Assert.Empty(departmentScreen.Data.Items);
        Assert.Equal(0, departmentScreen.Data.TotalCount);

        var departmentExcel =
            await _queries.GetDepartmentForExcelAsync(
                DepartmentExcelFilter(department.Id, EmployeeEvaluationStatus.Draft));

        Assert.False(departmentExcel.Success);
        Assert.Equal(EmptyDepartmentExportMessage, departmentExcel.Message);
        Assert.Null(departmentExcel.Data);
    }


    // =========================================================
    // 7. Closed-period scope guard still wins over the status
    // =========================================================

    [Fact]
    public async Task ScopeGuard_RejectsNonClosedScope_EvenWhenStatusSelected()
    {
        _context.EvaluationPeriods.Add(
            new EvaluationPeriod
            {
                Name = $"Period {PastYear}-{Month:00}",
                StartDate = new DateOnly(PastYear, Month, 1),
                EndDate = new DateOnly(
                    PastYear,
                    Month,
                    DateTime.DaysInMonth(PastYear, Month)),
                Status = EvaluationPeriodStatus.Open,
            });

        _context.SaveChanges();

        var queryResult =
            await _queries.GetAllEmployeesReportPagedAsync(
                AllEmployeesFilter(EmployeeEvaluationStatus.Draft));

        var excelResult =
            await _queries.GetForExcelAsync(
                AllEmployeesExcelFilter(EmployeeEvaluationStatus.Draft));

        Assert.False(queryResult.Success);
        Assert.Equal(NotClosedMessage, queryResult.Message);

        Assert.False(excelResult.Success);
        Assert.Equal(NotClosedMessage, excelResult.Message);
    }


    // =========================================================
    // 8. History stays Approved-only (no status contract)
    // =========================================================

    [Fact]
    public async Task HistoryReportAndExcel_RemainApprovedOnly()
    {
        var department = AddDepartment("Engineering");
        var employee = AddEmployee("Maria Stone", department);
        var template = AddTemplate();

        var period = AddClosedPeriod(PastYear, Month, 1);
        var secondPeriod = AddClosedPeriod(PastYear, Month, 15);

        AddEvaluation(
            employee,
            period,
            template,
            EmployeeEvaluationStatus.Approved,
            75m);

        AddEvaluation(
            employee,
            secondPeriod,
            template,
            EmployeeEvaluationStatus.Draft,
            10m);

        AddEvaluation(
            employee,
            secondPeriod,
            template,
            EmployeeEvaluationStatus.Rejected,
            20m);

        var screen =
            await _queries.GetHistoryReportPagedAsync(
                new EmployeeEvaluationHistoryReportFilterDto
                {
                    EmployeeId = employee.Id,
                    Year = PastYear,
                    Period = EvaluationReportPeriod.Monthly,
                    Month = Month,
                    PageNumber = 1,
                    PageSize = 20,
                });

        Assert.True(screen.Success, screen.Message);
        Assert.NotNull(screen.Data);
        Assert.Equal(1, screen.Data.TotalCount);
        Assert.Equal(75m, Assert.Single(screen.Data.Items).TotalScore);

        var excel =
            await _queries.GetEmployeeHistoryForExcelAsync(
                new EmployeeEvaluationHistoryExcelFilterDto
                {
                    EmployeeId = employee.Id,
                    Year = PastYear,
                    Period = EvaluationReportPeriod.Monthly,
                    Month = Month,
                });

        Assert.True(excel.Success, excel.Message);
        Assert.NotNull(excel.Data);
        Assert.Equal(1, excel.Data.Evaluations.Count);
        Assert.Equal(75m, excel.Data.Evaluations[0].TotalScore);
    }


    // =========================================================
    // 9. Monthly stays Approved-only (no status contract)
    // =========================================================

    [Fact]
    public async Task MonthlyReport_RemainsApprovedOnly()
    {
        var department = AddDepartment("Engineering");
        var employee = AddEmployee("Maria Stone", department);
        var template = AddTemplate();

        var period = AddClosedPeriod(PastYear, Month, 1);

        AddEvaluation(
            employee,
            period,
            template,
            EmployeeEvaluationStatus.Draft,
            40m);

        var draftOnly =
            await _queries.GetMonthlyReportAsync(
                new EmployeeEvaluationMonthlyReportFilterDto
                {
                    EmployeeId = employee.Id,
                    Year = PastYear,
                    Month = Month,
                });

        Assert.True(draftOnly.Success, draftOnly.Message);
        Assert.Null(draftOnly.Data);

        AddEvaluation(
            employee,
            period,
            template,
            EmployeeEvaluationStatus.Approved,
            88m);

        var withApproved =
            await _queries.GetMonthlyReportAsync(
                new EmployeeEvaluationMonthlyReportFilterDto
                {
                    EmployeeId = employee.Id,
                    Year = PastYear,
                    Month = Month,
                });

        Assert.True(withApproved.Success, withApproved.Message);
        Assert.NotNull(withApproved.Data);
        Assert.Equal(
            EmployeeEvaluationStatus.Approved,
            withApproved.Data.Status);
        Assert.Equal(88m, withApproved.Data.TotalScore);
    }


    // =========================================================
    // 10. Statistics keep counting all five statuses
    // =========================================================

    [Fact]
    public async Task Statistics_CountAllFiveStatuses_AndScopeEvaluatedToSubmittedApproved()
    {
        var department = AddDepartment("Engineering");
        var period = AddClosedPeriod(PastYear, Month, 1);
        var template = AddTemplate();

        foreach (var status in Enum.GetValues<EmployeeEvaluationStatus>())
        {
            var employee =
                AddEmployee(
                    $"Employee {status}",
                    department);

            AddEvaluation(
                employee,
                period,
                template,
                status,
                60m);
        }

        var statistics =
            await _queries.GetStatisticsAsync(
                PastYear,
                Month);

        Assert.True(statistics.Success, statistics.Message);
        Assert.NotNull(statistics.Data);
        Assert.Equal(1, statistics.Data.DraftEvaluations);
        Assert.Equal(1, statistics.Data.InProgressEvaluations);
        Assert.Equal(1, statistics.Data.SubmittedEvaluations);
        Assert.Equal(1, statistics.Data.ApprovedEvaluations);
        Assert.Equal(1, statistics.Data.RejectedEvaluations);

        // "Evaluated" deliberately stays Submitted|Approved
        Assert.Equal(2, statistics.Data.EvaluatedEmployees);
    }


    // =========================================================
    // 11. Paged list - each of the five statuses
    // =========================================================

    [Theory]
    [InlineData(EmployeeEvaluationStatus.Draft)]
    [InlineData(EmployeeEvaluationStatus.InProgress)]
    [InlineData(EmployeeEvaluationStatus.Submitted)]
    [InlineData(EmployeeEvaluationStatus.Approved)]
    [InlineData(EmployeeEvaluationStatus.Rejected)]
    public async Task PagedList_ReturnsOnlySelectedStatus(
        EmployeeEvaluationStatus status)
    {
        SeedFiveStatusEmployees();

        var result =
            await _queries.GetPagedAsync(
                ListFilter(status));

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);
        Assert.Equal(1, result.Data.TotalCount);

        var row = Assert.Single(result.Data.Items);
        Assert.Equal(status, row.Status);
        Assert.Equal(ExpectedNameFor(status), row.EmployeeName);
    }


    // =========================================================
    // 12. Paged list - undefined status rejected (same guard)
    // =========================================================

    [Fact]
    public async Task PagedList_UndefinedStatus_IsRejected()
    {
        SeedFiveStatusEmployees();

        var result =
            await _queries.GetPagedAsync(
                ListFilter((EmployeeEvaluationStatus)99));

        Assert.False(result.Success);
        Assert.Equal(UndefinedStatusMessage, result.Message);
        Assert.Null(result.Data);
    }


    // =========================================================
    // Helpers
    // =========================================================

    private static string ExpectedNameFor(
        EmployeeEvaluationStatus status)
    {
        return status switch
        {
            EmployeeEvaluationStatus.Draft => "Beta Quinn",
            EmployeeEvaluationStatus.InProgress => "Carl Adams",
            EmployeeEvaluationStatus.Submitted => "Zoe Turner",
            EmployeeEvaluationStatus.Approved => "Adam Baker",
            EmployeeEvaluationStatus.Rejected => "Maria Stone",
            _ => throw new ArgumentOutOfRangeException(
                nameof(status),
                status,
                null),
        };
    }

    /// <summary>
    /// One employee per status inside a single closed March scope.
    /// Returns the department so department-scoped tests can reuse it.
    /// Employee names are chosen so the default-scope test can assert
    /// the exact Submitted|Approved pair.
    /// </summary>
    private Department SeedFiveStatusEmployees()
    {
        var department = AddDepartment("Engineering");
        var period = AddClosedPeriod(PastYear, Month, 1);
        var template = AddTemplate();

        var seeded = new Dictionary<EmployeeEvaluationStatus, string>
        {
            [EmployeeEvaluationStatus.Approved] = "Adam Baker",
            [EmployeeEvaluationStatus.Submitted] = "Zoe Turner",
            [EmployeeEvaluationStatus.Draft] = "Beta Quinn",
            [EmployeeEvaluationStatus.InProgress] = "Carl Adams",
            [EmployeeEvaluationStatus.Rejected] = "Maria Stone",
        };

        foreach (var pair in seeded)
        {
            var employee =
                AddEmployee(pair.Value, department);

            AddEvaluation(
                employee,
                period,
                template,
                pair.Key,
                75m);
        }

        return department;
    }

    private static EmployeeEvaluationFilterDto
        ListFilter(EmployeeEvaluationStatus? status)
    {
        return new EmployeeEvaluationFilterDto
        {
            Year = PastYear,
            Month = Month,
            Status = status,
        };
    }

    private static EmployeeEvaluationReportFilterDto
        AllEmployeesFilter(EmployeeEvaluationStatus? status)
    {
        return new EmployeeEvaluationReportFilterDto
        {
            Year = PastYear,
            Period = EvaluationReportPeriod.Monthly,
            Month = Month,
            Status = status,
            PageNumber = 1,
            PageSize = 20,
        };
    }

    private static EmployeeEvaluationExcelFilterDto
        AllEmployeesExcelFilter(EmployeeEvaluationStatus? status)
    {
        return new EmployeeEvaluationExcelFilterDto
        {
            Year = PastYear,
            Period = EvaluationReportPeriod.Monthly,
            Month = Month,
            Status = status,
        };
    }

    private static EmployeeEvaluationDepartmentReportFilterDto
        DepartmentFilter(
            int departmentId,
            EmployeeEvaluationStatus? status)
    {
        return new EmployeeEvaluationDepartmentReportFilterDto
        {
            DepartmentId = departmentId,
            Year = PastYear,
            Period = EvaluationReportPeriod.Monthly,
            Month = Month,
            Status = status,
            PageNumber = 1,
            PageSize = 20,
        };
    }

    private static DepartmentEvaluationExcelFilterDto
        DepartmentExcelFilter(
            int departmentId,
            EmployeeEvaluationStatus? status)
    {
        return new DepartmentEvaluationExcelFilterDto
        {
            DepartmentId = departmentId,
            Year = PastYear,
            Period = EvaluationReportPeriod.Monthly,
            Month = Month,
            Status = status,
        };
    }

    private string AddUser(string fullName)
    {
        var userId =
            "user-" + Guid.NewGuid().ToString("N")[..10];

        _context.Users.Add(
            new ApplicationUser
            {
                Id = userId,
                UserName = userId,
                FullName = fullName,
            });

        _context.SaveChanges();

        return userId;
    }

    private Department AddDepartment(string nameEn)
    {
        var suffix =
            Guid.NewGuid().ToString("N")[..8];

        var department = new Department
        {
            Code = "D" + suffix,
            NameAr = "Department " + suffix,
            NameEn = nameEn,
        };

        _context.Departments.Add(department);
        _context.SaveChanges();

        return department;
    }

    private Employee AddEmployee(
        string fullName,
        Department department)
    {
        var userId =
            AddUser(fullName);

        var employee = new Employee
        {
            Phone = "0500000000",
            Salary = 10000m,
            HireDate = new DateTime(2024, 1, 1),
            UserId = userId,
            DepartmentId = department.Id,
        };

        _context.Employees.Add(employee);
        _context.SaveChanges();

        return employee;
    }

    private EvaluationPeriod AddClosedPeriod(
        int year,
        int month,
        int day)
    {
        var period = new EvaluationPeriod
        {
            Name = $"Period {year}-{month:00}-{day:00}",
            StartDate = new DateOnly(year, month, day),
            EndDate = new DateOnly(
                year,
                month,
                DateTime.DaysInMonth(year, month)),
            Status = EvaluationPeriodStatus.Closed,
        };

        _context.EvaluationPeriods.Add(period);
        _context.SaveChanges();

        return period;
    }

    private EvaluationTemplate AddTemplate()
    {
        var template = new EvaluationTemplate
        {
            Name = "Template " + Guid.NewGuid().ToString("N")[..8],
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

        return template;
    }

    private EmployeeEvaluation AddEvaluation(
        Employee employee,
        EvaluationPeriod period,
        EvaluationTemplate template,
        EmployeeEvaluationStatus status,
        decimal totalScore)
    {
        var evaluation = new EmployeeEvaluation
        {
            EmployeeId = employee.Id,
            EvaluatorId = _evaluatorId,
            PeriodId = period.Id,
            TemplateId = template.Id,
            TotalScore = totalScore,
            FinalRate = FinalRate.Good,
            Status = status,
        };

        _context.EmployeeEvaluations.Add(evaluation);
        _context.SaveChanges();

        return evaluation;
    }
}
