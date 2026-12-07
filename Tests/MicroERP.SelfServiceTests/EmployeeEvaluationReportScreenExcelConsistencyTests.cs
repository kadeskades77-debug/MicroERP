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
// Evaluation Reports - Screen vs Excel consistency (D8)
// Agent 2 moved the row building of the report tabs into shared
// helpers, so the paged screen queries and the Excel export
// queries must produce identical rows:
//   1. All-Employees - same rows ordered by EmployeeName ascending
//                      on BOTH sides, mixed Submitted+Approved
//                      group resolves to Approved on both sides
//   2. Pagination    - concatenated screen pages equal the
//                      export-all list and screen TotalCount equals
//                      the Excel row count for any PageSize
//   3. Department    - both sides TotalScore descending then
//                      EmployeeName ascending, shared status
//   4. History       - both sides carry the same period rows
//                      (Approved-only + explicit year filter)
//   5. Monthly       - items ordered by Criterion.SortOrder with
//                      equal headers; the not-found contracts
//                      intentionally differ (screen null-success vs
//                      Excel failure - pre-existing, asserted as-is)
// Employees are deliberately seeded in NON-alphabetical order so a
// missing OrderBy fails the ordering assertions.
// Runs on the EF InMemory provider with a unique database name per
// test instance: no shared database, no migrations, no schema.
// =========================================================
public sealed class EmployeeEvaluationReportScreenExcelConsistencyTests : IDisposable
{
    private static readonly int PastYear =
        DateTime.Today.Year - 1;

    private const int Month = 3;

    private readonly ApplicationDbContext _context;

    private readonly EmployeeEvaluationQueries _queries;

    private readonly string _evaluatorId;

    public EmployeeEvaluationReportScreenExcelConsistencyTests()
    {
        var options =
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(
                    $"eval-report-consistency-{Guid.NewGuid()}")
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
            AddUser("Report Evaluator");
    }

    public void Dispose()
    {
        _context.Dispose();
    }


    // =========================================================
    // 1. All-Employees: screen rows == Excel rows
    // =========================================================

    [Fact]
    public async Task AllEmployees_ScreenRows_MatchExcelRows_InOrderAndStatus()
    {
        SeedAllEmployeesRows();

        var expectedNames = new[]
        {
            "Adam Baker",
            "Beta Quinn",
            "Carl Adams",
            "Maria Stone",
            "Zoe Turner",
        };

        var screen =
            await _queries.GetAllEmployeesReportPagedAsync(
                new EmployeeEvaluationReportFilterDto
                {
                    Year = PastYear,
                    Period = EvaluationReportPeriod.Monthly,
                    Month = Month,
                    PageNumber = 1,
                    PageSize = 50,
                });

        Assert.True(screen.Success, screen.Message);
        Assert.NotNull(screen.Data);

        Assert.Equal(
            expectedNames,
            screen.Data.Items
                .Select(x => x.EmployeeName)
                .ToArray());

        var excel =
            await _queries.GetForExcelAsync(
                AllEmployeesExcelFilter());

        Assert.True(excel.Success, excel.Message);
        Assert.NotNull(excel.Data);

        Assert.Equal(
            expectedNames,
            excel.Data
                .Select(x => x.EmployeeName)
                .ToArray());

        Assert.Equal(screen.Data.Items.Count, excel.Data.Count);

        for (var i = 0; i < screen.Data.Items.Count; i++)
        {
            var screenRow = screen.Data.Items[i];
            var excelRow = excel.Data[i];

            Assert.Equal(screenRow.EmployeeName, excelRow.EmployeeName);
            Assert.Equal(screenRow.DepartmentName, excelRow.DepartmentName);
            Assert.Equal(screenRow.PeriodLabel, excelRow.PeriodLabel);
            Assert.Equal(screenRow.TotalScore, excelRow.TotalScore);
            Assert.Equal(screenRow.FinalRate, excelRow.FinalRate);
            Assert.Equal(screenRow.Status, excelRow.Status);
        }

        // Mixed Submitted + Approved group -> Approved on BOTH sides
        var screenAdam =
            screen.Data.Items.Single(
                x => x.EmployeeName == "Adam Baker");

        var excelAdam =
            excel.Data.Single(
                x => x.EmployeeName == "Adam Baker");

        Assert.Equal(
            EmployeeEvaluationStatus.Approved,
            screenAdam.Status);

        Assert.Equal(
            EmployeeEvaluationStatus.Approved,
            excelAdam.Status);

        // (70 Submitted + 90 Approved) / 2 = 80 on both sides
        Assert.Equal(80m, screenAdam.TotalScore);
        Assert.Equal(80m, excelAdam.TotalScore);
    }


    // =========================================================
    // 2. Pagination vs export-all
    // =========================================================

    [Fact]
    public async Task AllEmployees_ConcatenatedScreenPages_MatchExcelRows_AndTotalCount()
    {
        SeedAllEmployeesRows();

        var excel =
            await _queries.GetForExcelAsync(
                AllEmployeesExcelFilter());

        Assert.True(excel.Success, excel.Message);
        Assert.NotNull(excel.Data);
        Assert.Equal(5, excel.Data.Count);

        var screenRows =
            new List<AllEmployeeReportRowDto>();

        for (var pageNumber = 1; pageNumber <= 10; pageNumber++)
        {
            var page =
                await _queries.GetAllEmployeesReportPagedAsync(
                    new EmployeeEvaluationReportFilterDto
                    {
                        Year = PastYear,
                        Period = EvaluationReportPeriod.Monthly,
                        Month = Month,
                        PageNumber = pageNumber,
                        PageSize = 2,
                    });

            Assert.True(page.Success, page.Message);
            Assert.NotNull(page.Data);

            Assert.Equal(excel.Data.Count, page.Data.TotalCount);

            screenRows.AddRange(page.Data.Items);

            if (page.Data.Items.Count < 2)
            {
                break;
            }
        }

        Assert.Equal(excel.Data.Count, screenRows.Count);

        for (var i = 0; i < screenRows.Count; i++)
        {
            Assert.Equal(screenRows[i].EmployeeName, excel.Data[i].EmployeeName);
            Assert.Equal(screenRows[i].DepartmentName, excel.Data[i].DepartmentName);
            Assert.Equal(screenRows[i].PeriodLabel, excel.Data[i].PeriodLabel);
            Assert.Equal(screenRows[i].TotalScore, excel.Data[i].TotalScore);
            Assert.Equal(screenRows[i].FinalRate, excel.Data[i].FinalRate);
            Assert.Equal(screenRows[i].Status, excel.Data[i].Status);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(20)]
    [InlineData(500)]
    public async Task AllEmployees_TotalCount_MatchesExcelRowCount_ForAnyPageSize(
        int pageSize)
    {
        SeedAllEmployeesRows();

        var excel =
            await _queries.GetForExcelAsync(
                AllEmployeesExcelFilter());

        Assert.True(excel.Success, excel.Message);
        Assert.NotNull(excel.Data);

        var screen =
            await _queries.GetAllEmployeesReportPagedAsync(
                new EmployeeEvaluationReportFilterDto
                {
                    Year = PastYear,
                    Period = EvaluationReportPeriod.Monthly,
                    Month = Month,
                    PageNumber = 1,
                    PageSize = pageSize,
                });

        Assert.True(screen.Success, screen.Message);
        Assert.NotNull(screen.Data);

        Assert.Equal(excel.Data.Count, screen.Data.TotalCount);

        Assert.Equal(
            Math.Min(excel.Data.Count, screen.Data.PageSize),
            screen.Data.Items.Count);

        var secondPage =
            await _queries.GetAllEmployeesReportPagedAsync(
                new EmployeeEvaluationReportFilterDto
                {
                    Year = PastYear,
                    Period = EvaluationReportPeriod.Monthly,
                    Month = Month,
                    PageNumber = 2,
                    PageSize = 2,
                });

        Assert.True(secondPage.Success, secondPage.Message);
        Assert.NotNull(secondPage.Data);

        Assert.Equal(excel.Data.Count, secondPage.Data.TotalCount);
        Assert.Equal(2, secondPage.Data.Items.Count);
    }


    // =========================================================
    // 3. Department: TotalScore desc, then EmployeeName asc
    // =========================================================

    [Fact]
    public async Task Department_ScreenAndExcel_ShareOrderingAndStatus()
    {
        var engineering =
            SeedDepartmentRows();

        var expectedNames = new[]
        {
            "Adam Baker",      // 90 Approved
            "Carl Adams",      // 90 Approved (tie -> name asc)
            "Beta Quinn",      // 60 Submitted + 100 Approved -> 80
            "Maria Stone",     // 70 Approved (tie -> name asc)
            "Zoe Turner",      // 70 Submitted
        };

        var screen =
            await _queries.GetDepartmentReportPagedAsync(
                new EmployeeEvaluationDepartmentReportFilterDto
                {
                    DepartmentId = engineering.Id,
                    Year = PastYear,
                    Period = EvaluationReportPeriod.Monthly,
                    Month = Month,
                    PageNumber = 1,
                    PageSize = 50,
                });

        Assert.True(screen.Success, screen.Message);
        Assert.NotNull(screen.Data);

        Assert.Equal(
            expectedNames,
            screen.Data.Items
                .Select(x => x.EmployeeName)
                .ToArray());

        var excel =
            await _queries.GetDepartmentForExcelAsync(
                new DepartmentEvaluationExcelFilterDto
                {
                    DepartmentId = engineering.Id,
                    Year = PastYear,
                    Period = EvaluationReportPeriod.Monthly,
                    Month = Month,
                });

        Assert.True(excel.Success, excel.Message);
        Assert.NotNull(excel.Data);

        Assert.Equal(
            expectedNames,
            excel.Data.Employees
                .Select(x => x.EmployeeName)
                .ToArray());

        // The other department's high scorer must stay out
        Assert.DoesNotContain(
            screen.Data.Items,
            x => x.EmployeeName == "Oscar Wilde");

        Assert.DoesNotContain(
            excel.Data.Employees,
            x => x.EmployeeName == "Oscar Wilde");

        // Ordering contract: TotalScore desc, ties by EmployeeName asc
        AssertOrderIsScoreDescThenNameAsc(
            screen.Data.Items
                .Select(x => (x.EmployeeName, x.TotalScore)));

        AssertOrderIsScoreDescThenNameAsc(
            excel.Data.Employees
                .Select(x => (x.EmployeeName, x.TotalScore)));

        // Shared status derivation (GetPeriodStatus) on both sides
        var screenBeta =
            screen.Data.Items.Single(
                x => x.EmployeeName == "Beta Quinn");

        var excelBeta =
            excel.Data.Employees.Single(
                x => x.EmployeeName == "Beta Quinn");

        Assert.Equal(
            EmployeeEvaluationStatus.Approved,
            screenBeta.Status);

        Assert.Equal(
            EmployeeEvaluationStatus.Approved,
            excelBeta.Status);

        var screenZoe =
            screen.Data.Items.Single(
                x => x.EmployeeName == "Zoe Turner");

        var excelZoe =
            excel.Data.Employees.Single(
                x => x.EmployeeName == "Zoe Turner");

        Assert.Equal(
            EmployeeEvaluationStatus.Submitted,
            screenZoe.Status);

        Assert.Equal(
            EmployeeEvaluationStatus.Submitted,
            excelZoe.Status);

        for (var i = 0; i < screen.Data.Items.Count; i++)
        {
            var screenRow = screen.Data.Items[i];
            var excelRow = excel.Data.Employees[i];

            Assert.Equal(screenRow.EmployeeName, excelRow.EmployeeName);
            Assert.Equal(screenRow.TotalScore, excelRow.TotalScore);
            Assert.Equal(screenRow.FinalRate, excelRow.FinalRate);
            Assert.Equal(screenRow.Status, excelRow.Status);
        }
    }


    // =========================================================
    // 4. History: Approved-only + explicit year filter
    // =========================================================

    [Fact]
    public async Task History_ScreenAndExcel_ShareRows_WithApprovedOnlyAndYearFilter()
    {
        var department = AddDepartment("Engineering");
        var employee = AddEmployee("Maria Stone", department);
        var template = AddTemplate();

        var march = AddClosedPeriod(PastYear, Month, 1);
        var marchSecond = AddClosedPeriod(PastYear, Month, 15);
        var february = AddClosedPeriod(PastYear, 2, 1);
        var otherYearMarch = AddClosedPeriod(PastYear - 1, Month, 1);

        // Included: Approved, March, requested year
        AddEvaluation(
            employee,
            march,
            template,
            EmployeeEvaluationStatus.Approved,
            75m);

        // Excluded: Submitted (both sides are Approved-only)
        AddEvaluation(
            employee,
            marchSecond,
            template,
            EmployeeEvaluationStatus.Submitted,
            10m);

        // Excluded: wrong month
        AddEvaluation(
            employee,
            february,
            template,
            EmployeeEvaluationStatus.Approved,
            40m);

        // Excluded: wrong year (Excel receives the same explicit Year)
        AddEvaluation(
            employee,
            otherYearMarch,
            template,
            EmployeeEvaluationStatus.Approved,
            99m);

        var expectedPeriodLabel =
            new DateTime(2026, Month, 1).ToString("MMMM") +
            " " +
            PastYear;

        var screen =
            await _queries.GetHistoryReportPagedAsync(
                new EmployeeEvaluationHistoryReportFilterDto
                {
                    EmployeeId = employee.Id,
                    Year = PastYear,
                    Period = EvaluationReportPeriod.Monthly,
                    Month = Month,
                    PageNumber = 1,
                    PageSize = 50,
                });

        Assert.True(screen.Success, screen.Message);
        Assert.NotNull(screen.Data);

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

        Assert.Equal(screen.Data.Items.Count, excel.Data.Evaluations.Count);

        for (var i = 0; i < screen.Data.Items.Count; i++)
        {
            var screenRow = screen.Data.Items[i];
            var excelRow = excel.Data.Evaluations[i];

            Assert.Equal(screenRow.PeriodLabel, excelRow.PeriodLabel);
            Assert.Equal(screenRow.TotalScore, excelRow.TotalScore);
            Assert.Equal(screenRow.FinalRate, excelRow.FinalRate);
        }

        // Only the single Approved March row survives: 75 (not 42.5,
        // not 87, not 57.5) and it is labelled with the requested year
        var screenRow0 = screen.Data.Items.Single();
        var excelRow0 = excel.Data.Evaluations.Single();

        Assert.Equal(expectedPeriodLabel, screenRow0.PeriodLabel);
        Assert.Equal(expectedPeriodLabel, excelRow0.PeriodLabel);
        Assert.Equal(75m, screenRow0.TotalScore);
        Assert.Equal(75m, excelRow0.TotalScore);
        Assert.Equal(screenRow0.FinalRate, excelRow0.FinalRate);
        Assert.Equal(
            new DateTime(2026, Month, 1).ToString("MMMM") + " " + PastYear,
            excel.Data.Header.PeriodLabel);
    }


    // =========================================================
    // 5. Monthly: Criterion.SortOrder + equal headers
    // =========================================================

    [Fact]
    public async Task Monthly_ScreenAndExcel_ShareItemsOrderedBySortOrder_AndEqualHeaders()
    {
        var department = AddDepartment("Engineering");
        var employee = AddEmployee("Maria Stone", department);

        var period = AddClosedPeriod(PastYear, Month, 1);

        // Criteria created out of SortOrder sequence on purpose
        var template =
            new EvaluationTemplate
            {
                Name = "Template " + Guid.NewGuid().ToString("N")[..8],
            };

        var communication =
            new EvaluationCriterion
            {
                Name = "Communication",
                MaxScore = 100m,
                Weight = 1m,
                SortOrder = 1,
                Source = EvaluationCriterionSource.Manual,
                Template = template,
            };

        var quality =
            new EvaluationCriterion
            {
                Name = "Quality",
                MaxScore = 100m,
                Weight = 1m,
                SortOrder = 2,
                Source = EvaluationCriterionSource.Manual,
                Template = template,
            };

        var teamwork =
            new EvaluationCriterion
            {
                Name = "Teamwork",
                MaxScore = 100m,
                Weight = 1m,
                SortOrder = 3,
                Source = EvaluationCriterionSource.Manual,
                Template = template,
            };

        template.Criteria.Add(quality);
        template.Criteria.Add(teamwork);
        template.Criteria.Add(communication);

        _context.EvaluationTemplates.Add(template);
        _context.SaveChanges();

        var evaluation =
            AddEvaluation(
                employee,
                period,
                template,
                EmployeeEvaluationStatus.Approved,
                85m);

        // Items inserted in SortOrder 2, 3, 1 order so a missing
        // OrderBy(Criterion.SortOrder) yields a different sequence
        AddItem(evaluation, quality, 90m, "Quality notes.");
        AddItem(evaluation, teamwork, 80m, "Teamwork notes.");
        AddItem(evaluation, communication, 85m, "Communication notes.");

        var expectedCriterionNames = new[]
        {
            "Communication",
            "Quality",
            "Teamwork",
        };

        var screen =
            await _queries.GetMonthlyReportAsync(
                new EmployeeEvaluationMonthlyReportFilterDto
                {
                    EmployeeId = employee.Id,
                    Year = PastYear,
                    Month = Month,
                });

        Assert.True(screen.Success, screen.Message);
        Assert.NotNull(screen.Data);

        var excel =
            await _queries.GetEmployeeMonthlyReportAsync(
                new EmployeeMonthlyEvaluationExcelFilterDto
                {
                    EmployeeId = employee.Id,
                    Year = PastYear,
                    Month = Month,
                });

        Assert.True(excel.Success, excel.Message);
        Assert.NotNull(excel.Data);

        Assert.Equal(
            expectedCriterionNames,
            screen.Data.Items
                .Select(x => x.CriterionName)
                .ToArray());

        Assert.Equal(
            expectedCriterionNames,
            excel.Data.Items
                .Select(x => x.CriterionName)
                .ToArray());

        for (var i = 0; i < screen.Data.Items.Count; i++)
        {
            Assert.Equal(
                screen.Data.Items[i].Score,
                excel.Data.Items[i].Score);

            Assert.Equal(
                screen.Data.Items[i].Notes,
                excel.Data.Items[i].Notes);
        }

        // Equal headers
        Assert.Equal(screen.Data.EmployeeName, excel.Data.Header.EmployeeName);
        Assert.Equal(screen.Data.DepartmentName, excel.Data.Header.DepartmentName);
        Assert.Equal(screen.Data.PeriodName, excel.Data.Header.PeriodName);
        Assert.Equal(screen.Data.TotalScore, excel.Data.Header.TotalScore);
        Assert.Equal(screen.Data.FinalRate, excel.Data.Header.FinalRate);
        Assert.Equal(screen.Data.Status, excel.Data.Header.Status);
    }

    [Fact]
    public async Task Monthly_NotFound_ContractDiffers_ScreenSucceedsNull_ExcelFails()
    {
        // Pre-existing asymmetry: the screen query reports "no row"
        // as a successful null result while the Excel query reports
        // it as a failure. Asserted as-is; the two sides are NOT
        // required to be equal here.
        var department = AddDepartment("Engineering");
        var employee = AddEmployee("Maria Stone", department);

        AddClosedPeriod(PastYear, Month, 1);

        var screen =
            await _queries.GetMonthlyReportAsync(
                new EmployeeEvaluationMonthlyReportFilterDto
                {
                    EmployeeId = employee.Id,
                    Year = PastYear,
                    Month = Month,
                });

        Assert.True(screen.Success, screen.Message);
        Assert.Null(screen.Data);

        var excel =
            await _queries.GetEmployeeMonthlyReportAsync(
                new EmployeeMonthlyEvaluationExcelFilterDto
                {
                    EmployeeId = employee.Id,
                    Year = PastYear,
                    Month = Month,
                });

        Assert.False(excel.Success);
        Assert.False(string.IsNullOrWhiteSpace(excel.Message));
        Assert.Null(excel.Data);
    }


    // =========================================================
    // Helpers
    // =========================================================

    private void SeedAllEmployeesRows()
    {
        var engineering = AddDepartment("Engineering");
        var sales = AddDepartment("Sales");

        var period = AddClosedPeriod(PastYear, Month, 1);
        var secondPeriod = AddClosedPeriod(PastYear, Month, 15);

        var template = AddTemplate();

        // Insertion order is deliberately NOT alphabetical
        var zoe = AddEmployee("Zoe Turner", engineering);
        var adam = AddEmployee("Adam Baker", engineering);
        var maria = AddEmployee("Maria Stone", sales);
        var carl = AddEmployee("Carl Adams", sales);
        var beta = AddEmployee("Beta Quinn", sales);

        AddEvaluation(zoe, period, template, EmployeeEvaluationStatus.Approved, 70m);

        // Mixed status group: Submitted in one period, Approved in
        // another period of the same month
        AddEvaluation(adam, period, template, EmployeeEvaluationStatus.Submitted, 70m);
        AddEvaluation(adam, secondPeriod, template, EmployeeEvaluationStatus.Approved, 90m);

        AddEvaluation(maria, period, template, EmployeeEvaluationStatus.Approved, 85m);
        AddEvaluation(carl, period, template, EmployeeEvaluationStatus.Approved, 60m);
        AddEvaluation(beta, period, template, EmployeeEvaluationStatus.Approved, 95m);
    }

    private Department SeedDepartmentRows()
    {
        var engineering = AddDepartment("Engineering");
        var sales = AddDepartment("Sales");

        var period = AddClosedPeriod(PastYear, Month, 1);
        var secondPeriod = AddClosedPeriod(PastYear, Month, 15);

        var template = AddTemplate();

        var adam = AddEmployee("Adam Baker", engineering);
        var carl = AddEmployee("Carl Adams", engineering);
        var beta = AddEmployee("Beta Quinn", engineering);
        var maria = AddEmployee("Maria Stone", engineering);
        var zoe = AddEmployee("Zoe Turner", engineering);

        // Another department with the highest score of all: it must
        // never appear in the Engineering report
        var oscar = AddEmployee("Oscar Wilde", sales);

        AddEvaluation(adam, period, template, EmployeeEvaluationStatus.Approved, 90m);
        AddEvaluation(carl, period, template, EmployeeEvaluationStatus.Approved, 90m);

        AddEvaluation(beta, period, template, EmployeeEvaluationStatus.Submitted, 60m);
        AddEvaluation(beta, secondPeriod, template, EmployeeEvaluationStatus.Approved, 100m);

        AddEvaluation(maria, period, template, EmployeeEvaluationStatus.Approved, 70m);
        AddEvaluation(zoe, period, template, EmployeeEvaluationStatus.Submitted, 70m);
        AddEvaluation(oscar, period, template, EmployeeEvaluationStatus.Approved, 99m);

        return engineering;
    }

    private static void AssertOrderIsScoreDescThenNameAsc(
        IEnumerable<(string EmployeeName, decimal TotalScore)> rows)
    {
        var materialised = rows.ToList();

        for (var i = 1; i < materialised.Count; i++)
        {
            var previous = materialised[i - 1];
            var current = materialised[i];

            Assert.True(
                previous.TotalScore > current.TotalScore ||
                (previous.TotalScore == current.TotalScore &&
                 string.CompareOrdinal(previous.EmployeeName, current.EmployeeName) <= 0),
                $"Rows are not ordered by TotalScore desc then EmployeeName asc: " +
                $"'{previous.EmployeeName}' ({previous.TotalScore}) before " +
                $"'{current.EmployeeName}' ({current.TotalScore}).");
        }
    }

    private static EmployeeEvaluationExcelFilterDto
        AllEmployeesExcelFilter()
    {
        return new EmployeeEvaluationExcelFilterDto
        {
            Year = PastYear,
            Period = EvaluationReportPeriod.Monthly,
            Month = Month,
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

    private void AddItem(
        EmployeeEvaluation evaluation,
        EvaluationCriterion criterion,
        decimal score,
        string? notes)
    {
        _context.EmployeeEvaluationItems.Add(
            new EmployeeEvaluationItem
            {
                EmployeeEvaluationId = evaluation.Id,
                CriterionId = criterion.Id,
                Score = score,
                Notes = notes,
            });

        _context.SaveChanges();
    }
}
