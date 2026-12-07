using System.Text.Json;
using AutoMapper;
using MicroERP.Application.Common.Mappings;
using MicroERP.Application.Features.Payrolls.EmployeeLoans.DTOs;
using MicroERP.Application.Features.Payrolls.EmployeeLoans.Services;
using MicroERP.Application.Features.Payrolls.EmployeeLoans.Validators;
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

// EmployeeLoanService.CreateAsync uses BeginTransactionAsync, which the
// InMemory EF provider cannot run, so these facts use an ephemeral LocalDB
// database (see AttendanceCorrectionPhase2Tests for the same rationale).
// The database is created and dropped by the fixture; no development or
// hosting database is touched.
// All test classes sharing this disposable database join this collection
// so xunit never runs them in parallel against the same database name.
[CollectionDefinition("EmployeeLoanCreateTests")]
public sealed class EmployeeLoanCreateTestsCollection
{
}

public sealed class EmployeeLoanCreateTestEnvironment : IDisposable
{
    public const string DatabaseName = "MicroERP_EmployeeLoanCreate_Test";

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

    public EmployeeLoanCreateTestEnvironment()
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

    public EmployeeLoanCreateHarness CreateHarness() =>
        new(_options);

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

public sealed class EmployeeLoanCreateHarness : IDisposable
{
    public ApplicationDbContext Context { get; }

    public CapturingAuditService Audit { get; }

    public EmployeeLoanService Service { get; }

    public EmployeeLoanCreateHarness(
        DbContextOptions<ApplicationDbContext> options)
    {
        Context = new ApplicationDbContext(options, new FakeCurrentUser());
        Audit = new CapturingAuditService();

        var mapper = new MapperConfiguration(
                cfg => cfg.AddProfile<EmployeeLoanProfile>())
            .CreateMapper();

        Service = new EmployeeLoanService(
            Context,
            mapper,
            Audit,
            new CreateEmployeeLoanValidator(),
            new UpdateEmployeeLoanValidator(),
            new CreateEarlyRepaymentValidator());
    }

    public void Dispose()
    {
        Context.Dispose();
    }

    public Employee AddEmployee(
        string fullName = "Loan Test Employee",
        bool isActive = true)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];

        var department = new Department
        {
            Code = "D" + suffix,
            NameAr = "Department " + suffix,
            NameEn = "Department " + suffix,
        };

        var schedule = new WorkSchedule
        {
            Name = "Standard " + suffix,
            FirstShiftStart = new TimeOnly(8, 0),
            FirstShiftEnd = new TimeOnly(16, 0),
            MinimumWorkMinutes = 480,
        };

        var user = new ApplicationUser
        {
            Id = "loan-user-" + suffix,
            UserName = "loan-user-" + suffix,
            FullName = fullName,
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
            Status = EmployeeStatus.Active,
            IsActive = isActive,
        };

        Context.Employees.Add(employee);
        Context.SaveChanges();

        // Audit rules force IsActive = true / IsDeleted = false on insert,
        // so apply the intended flags after the row exists.
        if (!isActive)
        {
            employee.IsActive = false;
            Context.SaveChanges();
        }

        return employee;
    }

    public static CreateEmployeeLoanDto MakeDto(
        int employeeId,
        decimal totalAmount = 1200m,
        decimal installmentAmount = 100m,
        DateOnly? startDate = null,
        string? title = "Salary Advance")
    {
        return new CreateEmployeeLoanDto
        {
            EmployeeId = employeeId,
            Title = title!,
            TotalAmount = totalAmount,
            InstallmentAmount = installmentAmount,
            StartDate = startDate ?? DateOnly.FromDateTime(DateTime.Today),
        };
    }
}

[Collection("EmployeeLoanCreateTests")]
public sealed class EmployeeLoanCreateTests
    : IClassFixture<EmployeeLoanCreateTestEnvironment>,
      IDisposable
{
    private readonly EmployeeLoanCreateHarness _harness;

    public EmployeeLoanCreateTests(
        EmployeeLoanCreateTestEnvironment environment)
    {
        _harness = environment.CreateHarness();
    }

    public void Dispose()
    {
        _harness.Dispose();
    }


    // =========================================================
    // Title defaulting
    // =========================================================

    [Fact]
    public async Task Create_NullTitle_DefaultsToEmployeeLoan()
    {
        var employee = _harness.AddEmployee();

        var result = await _harness.Service.CreateAsync(
            EmployeeLoanCreateHarness.MakeDto(
                employee.Id, title: null));

        Assert.True(result.Success, result.Message);
        Assert.Equal(
            EmployeeLoanService.DefaultLoanTitle,
            result.Data!.Title);

        var persisted = await PersistedLoanAsync(result.Data.Id);
        Assert.Equal(EmployeeLoanService.DefaultLoanTitle, persisted.Title);
    }

    [Fact]
    public async Task Create_EmptyTitle_DefaultsToEmployeeLoan()
    {
        var employee = _harness.AddEmployee();

        var result = await _harness.Service.CreateAsync(
            EmployeeLoanCreateHarness.MakeDto(
                employee.Id, title: ""));

        Assert.True(result.Success, result.Message);
        Assert.Equal(EmployeeLoanService.DefaultLoanTitle, result.Data!.Title);
    }

    [Fact]
    public async Task Create_WhitespaceTitle_DefaultsToEmployeeLoan()
    {
        var employee = _harness.AddEmployee();

        var result = await _harness.Service.CreateAsync(
            EmployeeLoanCreateHarness.MakeDto(
                employee.Id, title: "   \t  "));

        Assert.True(result.Success, result.Message);
        Assert.Equal(EmployeeLoanService.DefaultLoanTitle, result.Data!.Title);
    }

    [Fact]
    public async Task Create_CustomTitle_IsPreservedAndTrimmed()
    {
        var employee = _harness.AddEmployee();

        var result = await _harness.Service.CreateAsync(
            EmployeeLoanCreateHarness.MakeDto(
                employee.Id, title: "  Salary Advance Q1  "));

        Assert.True(result.Success, result.Message);
        Assert.Equal("Salary Advance Q1", result.Data!.Title);

        var persisted = await PersistedLoanAsync(result.Data.Id);
        Assert.Equal("Salary Advance Q1", persisted.Title);
    }

    [Fact]
    public async Task Create_TitleOver200Characters_Rejected()
    {
        var employee = _harness.AddEmployee();
        var loansBefore = await _harness.Context.EmployeeLoans
            .AsNoTracking()
            .CountAsync();

        var result = await _harness.Service.CreateAsync(
            EmployeeLoanCreateHarness.MakeDto(
                employee.Id,
                title: new string('T', 201)));

        Assert.False(result.Success);
        Assert.Contains(
            "200",
            result.Message,
            StringComparison.OrdinalIgnoreCase);

        var loansAfter = await _harness.Context.EmployeeLoans
            .AsNoTracking()
            .CountAsync();

        Assert.Equal(loansBefore, loansAfter);
    }


    // =========================================================
    // Validator allows a missing Title (service applies the default)
    // =========================================================

    [Fact]
    public async Task Validator_NullTitle_IsValid()
    {
        var validator = new CreateEmployeeLoanValidator();

        var dto = EmployeeLoanCreateHarness.MakeDto(1, title: null);
        var result = await validator.ValidateAsync(dto);

        Assert.True(result.IsValid, string.Join("; ", result.Errors));
    }

    [Fact]
    public async Task Validator_EmptyAndWhitespaceTitles_AreValid()
    {
        var validator = new CreateEmployeeLoanValidator();

        foreach (var title in new[] { "", "   " })
        {
            var dto = EmployeeLoanCreateHarness.MakeDto(1, title: title);
            var result = await validator.ValidateAsync(dto);

            Assert.True(
                result.IsValid,
                $"'{title}' => " + string.Join("; ", result.Errors));
        }
    }

    [Fact]
    public async Task Validator_TitleOver200Characters_Rejected()
    {
        var validator = new CreateEmployeeLoanValidator();

        var dto = EmployeeLoanCreateHarness.MakeDto(
            1,
            title: new string('T', 201));

        var result = await validator.ValidateAsync(dto);

        Assert.False(result.IsValid);
    }


    // =========================================================
    // Request contract (frontend <-> backend property names)
    // =========================================================

    [Fact]
    public void CreateRequest_JsonContract_BindsInstallmentAmountAndDateOnly()
    {
        // Mirrors the ASP.NET Core / System.Text.Json web defaults that
        // bind the frontend payload onto CreateEmployeeLoanDto.
        var json =
            "{" +
            "\"employeeId\":7," +
            "\"title\":\"Employee Loan\"," +
            "\"totalAmount\":1000," +
            "\"installmentAmount\":250," +
            "\"startDate\":\"2026-03-15\"," +
            "\"notes\":\"note\"," +
            "\"numberOfInstallments\":4," +
            "\"monthlyDeduction\":250" +
            "}";

        var dto = JsonSerializer.Deserialize<CreateEmployeeLoanDto>(
            json,
            new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

        Assert.Equal(7, dto.EmployeeId);
        Assert.Equal("Employee Loan", dto.Title);
        Assert.Equal(1000m, dto.TotalAmount);
        Assert.Equal(250m, dto.InstallmentAmount);
        Assert.Equal(new DateOnly(2026, 3, 15), dto.StartDate);
        Assert.Equal("note", dto.Notes);
    }

    [Fact]
    public void CreateDto_DoesNotExposeNumberOfInstallmentsOrMonthlyDeduction()
    {
        var propertyNames = typeof(CreateEmployeeLoanDto)
            .GetProperties()
            .Select(p => p.Name)
            .ToHashSet(StringComparer.Ordinal);

        // CLR property names; the JSON contract uses camelCase equivalents
        // verified by the serialization tests above.
        Assert.Contains("InstallmentAmount", propertyNames);
        Assert.DoesNotContain("NumberOfInstallments", propertyNames);
        Assert.DoesNotContain("MonthlyDeduction", propertyNames);
    }

    [Fact]
    public void CreateRequest_SerializedBack_UsesInstallmentAmount()
    {
        var dto = new CreateEmployeeLoanDto
        {
            EmployeeId = 1,
            Title = "Employee Loan",
            TotalAmount = 900m,
            InstallmentAmount = 300m,
            StartDate = new DateOnly(2026, 2, 1),
            Notes = null,
        };

        var json = JsonSerializer.Serialize(
            dto,
            new JsonSerializerOptions(JsonSerializerDefaults.Web));

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        Assert.Equal(300m, root.GetProperty("installmentAmount").GetDecimal());
        Assert.Equal("2026-02-01", root.GetProperty("startDate").GetString());
        Assert.True(root.TryGetProperty("title", out _));
        Assert.False(root.TryGetProperty("monthlyDeduction", out _));
        Assert.False(root.TryGetProperty("numberOfInstallments", out _));
    }


    // =========================================================
    // Existing business rules preserved
    // =========================================================

    [Fact]
    public async Task Create_UnknownEmployee_Rejected()
    {
        var result = await _harness.Service.CreateAsync(
            EmployeeLoanCreateHarness.MakeDto(employeeId: 999999));

        Assert.False(result.Success);
        Assert.Contains(
            "Active employee not found",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Create_InactiveEmployee_Rejected()
    {
        var employee = _harness.AddEmployee(isActive: false);

        var result = await _harness.Service.CreateAsync(
            EmployeeLoanCreateHarness.MakeDto(employee.Id));

        Assert.False(result.Success);
        Assert.Contains(
            "Active employee not found",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Create_NonPositiveTotalAmount_Rejected()
    {
        var employee = _harness.AddEmployee();

        var result = await _harness.Service.CreateAsync(
            EmployeeLoanCreateHarness.MakeDto(
                employee.Id,
                totalAmount: 0m,
                installmentAmount: 100m));

        Assert.False(result.Success);
        Assert.Contains(
            "greater than zero",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Create_NonPositiveMonthlyDeduction_Rejected()
    {
        var employee = _harness.AddEmployee();

        var result = await _harness.Service.CreateAsync(
            EmployeeLoanCreateHarness.MakeDto(
                employee.Id,
                totalAmount: 1000m,
                installmentAmount: 0m));

        Assert.False(result.Success);
        Assert.Contains(
            "Installment amount must be greater than zero",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Create_MonthlyDeductionAboveTotalAmount_Rejected()
    {
        var employee = _harness.AddEmployee();

        var result = await _harness.Service.CreateAsync(
            EmployeeLoanCreateHarness.MakeDto(
                employee.Id,
                totalAmount: 500m,
                installmentAmount: 600m));

        Assert.False(result.Success);
        Assert.Contains(
            "cannot be greater than total",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
    }


    // =========================================================
    // Backend-generated schedule preserved
    // =========================================================

    [Fact]
    public async Task Create_DerivesInstallmentCountAndSchedule()
    {
        var employee = _harness.AddEmployee();

        var today = DateOnly.FromDateTime(DateTime.Today);
        var expectedStart = new DateOnly(today.Year, today.Month, 1);

        // 1000 / 300 -> ceil = 4 installments, all backend-generated.
        var result = await _harness.Service.CreateAsync(
            EmployeeLoanCreateHarness.MakeDto(
                employee.Id,
                totalAmount: 1000m,
                installmentAmount: 300m,
                startDate: today,
                title: "Derived Schedule"));

        Assert.True(result.Success, result.Message);

        var loan = result.Data!;

        Assert.Equal(4, loan.NumberOfInstallments);
        Assert.Equal(1000m, loan.RemainingAmount);
        Assert.Equal(0m, loan.PaidAmount);
        Assert.Equal(LoanStatus.Active, loan.Status);

        // Start date is normalized to the first day of the month.
        Assert.Equal(expectedStart, loan.StartDate);

        _harness.Context.ChangeTracker.Clear();

        var installments = await _harness.Context.EmployeeLoanInstallments
            .AsNoTracking()
            .Where(x => x.EmployeeLoanId == loan.Id)
            .OrderBy(x => x.InstallmentNumber)
            .ToListAsync();

        Assert.Equal(4, installments.Count);
        Assert.Equal(
            new[]
            {
                expectedStart,
                expectedStart.AddMonths(1),
                expectedStart.AddMonths(2),
                expectedStart.AddMonths(3),
            },
            installments.Select(x => x.DueDate).ToArray());
        Assert.Equal(1000m, installments.Sum(x => x.Amount));
        Assert.All(
            installments,
            x => Assert.Equal(LoanInstallmentStatus.Pending, x.Status));
    }

    [Fact]
    public async Task Create_OverlappingActiveLoan_Rejected()
    {
        var employee = _harness.AddEmployee();

        var today = DateOnly.FromDateTime(DateTime.Today);
        var firstDayOfCurrentMonth =
            new DateOnly(today.Year, today.Month, 1);

        var first = await _harness.Service.CreateAsync(
            EmployeeLoanCreateHarness.MakeDto(
                employee.Id,
                totalAmount: 1200m,
                installmentAmount: 100m,
                startDate: today));

        Assert.True(first.Success, first.Message);

        var second = await _harness.Service.CreateAsync(
            EmployeeLoanCreateHarness.MakeDto(
                employee.Id,
                totalAmount: 600m,
                installmentAmount: 100m,
                startDate: firstDayOfCurrentMonth));

        Assert.False(second.Success);
        Assert.Contains(
            "overlapping",
            second.Message,
            StringComparison.OrdinalIgnoreCase);
    }


    // =========================================================
    // Helpers
    // =========================================================

    private async Task<EmployeeLoan> PersistedLoanAsync(int loanId)
    {
        _harness.Context.ChangeTracker.Clear();

        return await _harness.Context.EmployeeLoans
            .AsNoTracking()
            .SingleAsync(x => x.Id == loanId);
    }
}
