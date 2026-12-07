using System.Reflection;
using Micro_ERP.Controllers.EmployeeControllers;
using MicroERP.Application;
using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Authorization.Providers;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Employees.DTOs;
using MicroERP.Application.Features.Employees.Interfaces;
using MicroERP.Application.Features.Payrolls.EmployeeBankAccounts.DTOs;
using MicroERP.Application.Features.Payrolls.EmployeeBankAccounts.Interfaces;
using MicroERP.Application.Features.Payrolls.EmployeeBankAccounts.Services;
using MicroERP.Application.Features.Payrolls.EmployeeBankAccounts.Validators;
using MicroERP.Domin.Entities.EmployeeAttendance;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Entities.Payrolls;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;
using MicroERP.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MicroERP.SelfServiceTests;

// EmployeeBankAccountService.CreateAsync/UpdateAsync use explicit
// transactions, which the InMemory provider cannot run. These tests use an
// ephemeral LocalDB database (same approach as EmployeeLoanCreateTests).
// The database is created and dropped by the fixture; no development or
// hosting database is touched.
[CollectionDefinition("EmployeeBankAccountTests")]
public sealed class EmployeeBankAccountTestsCollection
{
}

public sealed class EmployeeBankAccountTestEnvironment : IDisposable
{
    public const string DatabaseName = "MicroERP_EmployeeBankAccount_Test";

    public static readonly string ConnectionString =
        $"Server=(localdb)\\MSSQLLocalDB;Database={DatabaseName};" +
        "Trusted_Connection=True;TrustServerCertificate=True;" +
        "Connect Timeout=60;Command Timeout=300";

    private const string MasterConnectionString =
        "Server=(localdb)\\MSSQLLocalDB;Database=master;" +
        "Trusted_Connection=True;TrustServerCertificate=True;" +
        "Connect Timeout=60;Command Timeout=300";

    private readonly DbContextOptions<ApplicationDbContext> _options;

    private readonly SqlConnection _keepAlive;

    public EmployeeBankAccountTestEnvironment()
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

        _keepAlive = new SqlConnection(ConnectionString);
        _keepAlive.Open();
    }

    public EmployeeBankAccountHarness CreateHarness() =>
        new(_options);

    public void Dispose()
    {
        _keepAlive.Dispose();
        SqlConnection.ClearAllPools();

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

public sealed class EmployeeBankAccountHarness : IDisposable
{
    public ApplicationDbContext Context { get; }

    public CapturingAuditService Audit { get; }

    public FakeEmployeeQueries EmployeeQueries { get; }

    public EmployeeBankAccountService Service { get; }

    public EmployeeBankAccountHarness(
        DbContextOptions<ApplicationDbContext> options)
    {
        Context = new ApplicationDbContext(options, new FakeCurrentUser());
        Audit = new CapturingAuditService();
        EmployeeQueries = new FakeEmployeeQueries();

        Service = new EmployeeBankAccountService(
            Context,
            Audit,
            EmployeeQueries,
            new CreateEmployeeBankAccountValidator(),
            new UpdateEmployeeBankAccountValidator());
    }

    public void Dispose()
    {
        Context.Dispose();
    }

    public Employee AddEmployee(
        string fullName = "Bank Account Test Employee",
        string? userId = null)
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
            Id = userId ?? "bank-user-" + suffix,
            UserName = "bank-user-" + suffix,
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
            IsActive = true,
        };

        Context.Employees.Add(employee);
        Context.SaveChanges();

        return employee;
    }

    public static CreateEmployeeBankAccountDto CreateDto(
        string bankName = "Test Bank",
        string accountNumber = "1234567890",
        string? iban = null,
        bool isPrimary = false)
    {
        return new CreateEmployeeBankAccountDto
        {
            BankName = bankName,
            AccountNumber = accountNumber,
            IBAN = iban,
            IsPrimary = isPrimary,
        };
    }

    public static UpdateEmployeeBankAccountDto UpdateDto(
        string bankName = "Updated Bank",
        string? accountNumber = "9876543210",
        string? iban = null,
        bool removeIban = false)
    {
        return new UpdateEmployeeBankAccountDto
        {
            BankName = bankName,
            AccountNumber = accountNumber,
            IBAN = iban,
            RemoveIban = removeIban,
        };
    }
}

public sealed class FakeEmployeeQueries : IEmployeeQueries
{
    private readonly Dictionary<string, Employee> _byUserId =
        new(StringComparer.Ordinal);

    public void MapUser(string userId, Employee employee)
    {
        _byUserId[userId] = employee;
    }

    public Task<Employee?> GetByUserIdAsync(string userId)
    {
        return Task.FromResult(
            _byUserId.TryGetValue(userId, out var employee)
                ? employee
                : null);
    }

    public Task<Employee?> GetByIdAsync(int id) =>
        throw new NotSupportedException();

    public Task<Employee?> GetByIdWithDepartmentAsync(int id) =>
        throw new NotSupportedException();

    public Task<Employee?> GetByIdWithUserAsync(int id) =>
        throw new NotSupportedException();

    public Task<Employee?> GetByIdWithUserAndDepartmentAsync(int id) =>
        throw new NotSupportedException();

    public Task<bool> ExistsAsync(int id) =>
        throw new NotSupportedException();

    public Task<bool> PhoneExistsAsync(string phone) =>
        throw new NotSupportedException();

    public Task<bool> PhoneExistsAsync(string phone, int excludeEmployeeId) =>
        throw new NotSupportedException();

    public Task<List<EmployeeListDto>> GetAllAsync(
        EmployeeFilterDto? filter = null) =>
        throw new NotSupportedException();

    public Task<List<EmployeeListDto>> GetDeletedAsync() =>
        throw new NotSupportedException();

    public Task<Employee?> GetDeletedByIdAsync(int id) =>
        throw new NotSupportedException();
}

// =========================================================
// Permission / DI / controller-policy contract
// =========================================================

public sealed class EmployeeBankAccountPermissionTests
{
    [Fact]
    public void PermissionConstants_MatchExpectedKeys()
    {
        Assert.Equal(
            "HR.EmployeeBankAccount.View",
            HRPermissions.EmployeeBankAccount.View);
        Assert.Equal(
            "HR.EmployeeBankAccount.Create",
            HRPermissions.EmployeeBankAccount.Create);
        Assert.Equal(
            "HR.EmployeeBankAccount.Update",
            HRPermissions.EmployeeBankAccount.Update);
        Assert.Equal(
            "HR.EmployeeBankAccount.Delete",
            HRPermissions.EmployeeBankAccount.Delete);

        Assert.Equal(
            "BankAccount.My",
            EmployeePermissions.BankAccount.My);
    }

    [Fact]
    public void HRDefinitionProvider_SeedsBankAccountGroupAndFourPermissions()
    {
        var provider = new HRDefinitionProvider();

        var group = Assert.Single(
            provider.Groups,
            x => x.Key == "EmployeeBankAccount");

        Assert.Equal("Employee Bank Accounts", group.Name);
        Assert.True(group.IsSystem);

        var permissions = provider.GetPermissions()
            .Where(x => x.GroupKey == "EmployeeBankAccount")
            .ToList();

        Assert.Equal(4, permissions.Count);

        Assert.Equal(
            "View Employee Bank Accounts",
            Assert.Single(
                permissions,
                x => x.Key == HRPermissions.EmployeeBankAccount.View).Name);
        Assert.Equal(
            "Create Employee Bank Account",
            Assert.Single(
                permissions,
                x => x.Key == HRPermissions.EmployeeBankAccount.Create).Name);
        Assert.Equal(
            "Update Employee Bank Account",
            Assert.Single(
                permissions,
                x => x.Key == HRPermissions.EmployeeBankAccount.Update).Name);
        Assert.Equal(
            "Delete Employee Bank Account",
            Assert.Single(
                permissions,
                x => x.Key == HRPermissions.EmployeeBankAccount.Delete).Name);
    }

    [Fact]
    public void EmployeeDefinitionProvider_SeedsSelfServiceBankAccountPermission()
    {
        var permission = Assert.Single(
            new EmployeeDefinitionProvider().GetPermissions(),
            x => x.Key == EmployeePermissions.BankAccount.My);

        Assert.Equal("Employee", permission.GroupKey);
        Assert.Equal("My Bank Accounts", permission.Name);
    }

    [Fact]
    public void AddApplication_RegistersEmployeeBankAccountServiceAsScoped()
    {
        var services = new ServiceCollection();

        services.AddApplication();

        var descriptor = Assert.Single(
            services,
            x => x.ServiceType == typeof(IEmployeeBankAccountService));

        Assert.Equal(
            typeof(EmployeeBankAccountService),
            descriptor.ImplementationType);
        Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);
    }

    [Theory]
    [InlineData(
        nameof(EmployeeBankAccountsController.GetAll),
        HRPermissions.EmployeeBankAccount.View)]
    [InlineData(
        nameof(EmployeeBankAccountsController.GetById),
        HRPermissions.EmployeeBankAccount.View)]
    [InlineData(
        nameof(EmployeeBankAccountsController.Create),
        HRPermissions.EmployeeBankAccount.Create)]
    [InlineData(
        nameof(EmployeeBankAccountsController.Update),
        HRPermissions.EmployeeBankAccount.Update)]
    [InlineData(
        nameof(EmployeeBankAccountsController.SetPrimary),
        HRPermissions.EmployeeBankAccount.Update)]
    [InlineData(
        nameof(EmployeeBankAccountsController.Activate),
        HRPermissions.EmployeeBankAccount.Update)]
    [InlineData(
        nameof(EmployeeBankAccountsController.Deactivate),
        HRPermissions.EmployeeBankAccount.Update)]
    [InlineData(
        nameof(EmployeeBankAccountsController.Delete),
        HRPermissions.EmployeeBankAccount.Delete)]
    public void ManagementController_Actions_CarryExpectedPolicy(
        string actionName,
        string expectedPolicy)
    {
        var method = typeof(EmployeeBankAccountsController)
            .GetMethod(actionName);

        Assert.NotNull(method);

        var authorize = Assert.Single(
            method!.GetCustomAttributes(
                    typeof(AuthorizeAttribute),
                    inherit: true)
                .Cast<AuthorizeAttribute>());

        Assert.Equal(expectedPolicy, authorize.Policy);
    }

    [Fact]
    public void SelfServiceController_UsesBankAccountMyPolicy()
    {
        var method = typeof(MyEmployeeController)
            .GetMethod(nameof(MyEmployeeController.GetMyBankAccounts));

        Assert.NotNull(method);

        var authorize = Assert.Single(
            method!.GetCustomAttributes(
                    typeof(AuthorizeAttribute),
                    inherit: true)
                .Cast<AuthorizeAttribute>());

        Assert.Equal(
            EmployeePermissions.BankAccount.My,
            authorize.Policy);
    }
}

// =========================================================
// Validator contract
// =========================================================

public sealed class EmployeeBankAccountValidatorTests
{
    [Fact]
    public void CreateValidator_RejectsMissingRequiredFields()
    {
        var result = new CreateEmployeeBankAccountValidator()
            .Validate(new CreateEmployeeBankAccountDto());

        Assert.False(result.IsValid);
        Assert.Contains(
            result.Errors,
            x => x.ErrorMessage == "Bank name is required.");
        Assert.Contains(
            result.Errors,
            x => x.ErrorMessage == "Account number is required.");
    }

    [Fact]
    public void CreateValidator_RejectsOverlongValues()
    {
        var result = new CreateEmployeeBankAccountValidator()
            .Validate(new CreateEmployeeBankAccountDto
            {
                BankName = new string('B', 101),
                AccountNumber = new string('A', 51),
                BranchName = new string('R', 101),
                IBAN = new string('I', 51),
            });

        Assert.False(result.IsValid);
        Assert.Contains(
            result.Errors,
            x => x.ErrorMessage == "Bank name cannot exceed 100 characters.");
        Assert.Contains(
            result.Errors,
            x => x.ErrorMessage == "Account number cannot exceed 50 characters.");
        Assert.Contains(
            result.Errors,
            x => x.ErrorMessage == "Branch name cannot exceed 100 characters.");
        Assert.Contains(
            result.Errors,
            x => x.ErrorMessage == "IBAN cannot exceed 50 characters.");
    }

    [Fact]
    public void UpdateValidator_RequiresBankNameButAllowsBlankAccountNumber()
    {
        var result = new UpdateEmployeeBankAccountValidator()
            .Validate(new UpdateEmployeeBankAccountDto());

        Assert.False(result.IsValid);
        Assert.Contains(
            result.Errors,
            x => x.ErrorMessage == "Bank name is required.");

        // Blank/null account number means "preserve the existing value".
        Assert.DoesNotContain(
            result.Errors,
            x => x.ErrorMessage == "Account number is required.");
    }
}

// =========================================================
// Service / persistence / audit / ownership behavior
// =========================================================

[Collection("EmployeeBankAccountTests")]
public sealed class EmployeeBankAccountServiceTests
    : IClassFixture<EmployeeBankAccountTestEnvironment>,
      IDisposable
{
    private readonly EmployeeBankAccountHarness _harness;

    public EmployeeBankAccountServiceTests(
        EmployeeBankAccountTestEnvironment environment)
    {
        _harness = environment.CreateHarness();
    }

    public void Dispose()
    {
        _harness.Dispose();
    }

    [Fact]
    public async Task Create_ValidAccount_PersistsAndWritesAudit()
    {
        var employee = _harness.AddEmployee();

        var result = await _harness.Service.CreateAsync(
            employee.Id,
            EmployeeBankAccountHarness.CreateDto(
                bankName: "First Bank",
                accountNumber: "111122223333",
                isPrimary: true));

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);
        Assert.Equal(employee.Id, result.Data!.EmployeeId);
        Assert.True(result.Data.IsPrimary);
        Assert.True(result.Data.IsActive);

        var audit = Assert.Single(_harness.Audit.Calls);
        Assert.Equal("Create", audit.Action);
        Assert.Equal("EmployeeBankAccount", audit.EntityName);
        Assert.Equal(result.Data.Id.ToString(), audit.EntityId);
        Assert.Null(audit.OldValuesJson);
        Assert.Contains("\"BankName\":\"First Bank\"", audit.NewValuesJson);
    }

    [Fact]
    public async Task Create_DuplicateIban_Rejected()
    {
        var employee = _harness.AddEmployee();

        var first = await _harness.Service.CreateAsync(
            employee.Id,
            EmployeeBankAccountHarness.CreateDto(
                accountNumber: "1111",
                iban: "JO94CBJO0010000000000131000302"));

        Assert.True(first.Success, first.Message);

        var duplicate = await _harness.Service.CreateAsync(
            employee.Id,
            EmployeeBankAccountHarness.CreateDto(
                bankName: "Other Bank",
                accountNumber: "2222",
                iban: "jo94 cbjo 0010 0000 0000 0131 0003 02"));

        Assert.False(duplicate.Success);
        Assert.Equal(
            "This IBAN is already registered for this employee.",
            duplicate.Message);
    }

    [Fact]
    public async Task Create_DuplicateAccountAndBankWithoutIban_Rejected()
    {
        var employee = _harness.AddEmployee();

        var first = await _harness.Service.CreateAsync(
            employee.Id,
            EmployeeBankAccountHarness.CreateDto(
                bankName: "Test Bank",
                accountNumber: "1234567890"));

        Assert.True(first.Success, first.Message);

        var duplicate = await _harness.Service.CreateAsync(
            employee.Id,
            EmployeeBankAccountHarness.CreateDto(
                bankName: "  test   bank ",
                accountNumber: "123 456 7890"));

        Assert.False(duplicate.Success);
        Assert.Equal(
            "This account number is already registered for this employee at the same bank.",
            duplicate.Message);
    }

    [Fact]
    public async Task Create_SecondPrimary_DemotesExistingPrimary()
    {
        var employee = _harness.AddEmployee();

        var first = await _harness.Service.CreateAsync(
            employee.Id,
            EmployeeBankAccountHarness.CreateDto(
                bankName: "First Bank",
                accountNumber: "1111",
                isPrimary: true));

        Assert.True(first.Success, first.Message);

        var second = await _harness.Service.CreateAsync(
            employee.Id,
            EmployeeBankAccountHarness.CreateDto(
                bankName: "Second Bank",
                accountNumber: "2222",
                isPrimary: true));

        Assert.True(second.Success, second.Message);

        var accounts = await _harness.Context.EmployeeBankAccounts
            .AsNoTracking()
            .Where(x => x.EmployeeId == employee.Id)
            .ToListAsync();

        Assert.Equal(2, accounts.Count);
        Assert.False(accounts.Single(x => x.Id == first.Data!.Id).IsPrimary);
        Assert.True(accounts.Single(x => x.Id == second.Data!.Id).IsPrimary);
    }

    [Fact]
    public async Task SetPrimary_InactiveAccount_Rejected()
    {
        var employee = _harness.AddEmployee();

        var created = await _harness.Service.CreateAsync(
            employee.Id,
            EmployeeBankAccountHarness.CreateDto(
                bankName: "Inactive Bank",
                accountNumber: "1111"));

        Assert.True(created.Success, created.Message);

        var deactivated = await _harness.Service.DeactivateAsync(
            employee.Id,
            created.Data!.Id);

        Assert.True(deactivated.Success, deactivated.Message);

        var result = await _harness.Service.SetPrimaryAsync(
            employee.Id,
            created.Data.Id);

        Assert.False(result.Success);
        Assert.Equal(
            "An inactive bank account cannot be made primary.",
            result.Message);
    }

    [Fact]
    public async Task SetPrimary_SwitchesPrimaryAndWritesAudit()
    {
        var employee = _harness.AddEmployee();

        var first = await _harness.Service.CreateAsync(
            employee.Id,
            EmployeeBankAccountHarness.CreateDto(
                bankName: "First Bank",
                accountNumber: "1111",
                isPrimary: true));

        var second = await _harness.Service.CreateAsync(
            employee.Id,
            EmployeeBankAccountHarness.CreateDto(
                bankName: "Second Bank",
                accountNumber: "2222"));

        Assert.True(first.Success, first.Message);
        Assert.True(second.Success, second.Message);

        var result = await _harness.Service.SetPrimaryAsync(
            employee.Id,
            second.Data!.Id);

        Assert.True(result.Success, result.Message);
        Assert.True(result.Data!.IsPrimary);

        var accounts = await _harness.Context.EmployeeBankAccounts
            .AsNoTracking()
            .Where(x => x.EmployeeId == employee.Id)
            .ToListAsync();

        Assert.False(accounts.Single(x => x.Id == first.Data!.Id).IsPrimary);
        Assert.True(accounts.Single(x => x.Id == second.Data.Id).IsPrimary);

        var audit = Assert.Single(
            _harness.Audit.Calls,
            x => x.Action == "Update");
        Assert.Contains("\"IsPrimary\":true", audit.NewValuesJson);
    }

    [Fact]
    public async Task Deactivate_PrimaryAccount_ClearsPrimaryAndWritesAudit()
    {
        var employee = _harness.AddEmployee();

        var created = await _harness.Service.CreateAsync(
            employee.Id,
            EmployeeBankAccountHarness.CreateDto(
                bankName: "Primary Bank",
                accountNumber: "1111",
                isPrimary: true));

        Assert.True(created.Success, created.Message);

        var result = await _harness.Service.DeactivateAsync(
            employee.Id,
            created.Data!.Id);

        Assert.True(result.Success, result.Message);

        var persisted = await _harness.Context.EmployeeBankAccounts
            .AsNoTracking()
            .SingleAsync(x => x.Id == created.Data.Id);

        Assert.False(persisted.IsActive);
        Assert.False(persisted.IsPrimary);

        var audit = Assert.Single(
            _harness.Audit.Calls,
            x => x.Action == "Deactivate");
        Assert.Contains("\"IsActive\":false", audit.NewValuesJson);
        Assert.Contains("\"IsPrimary\":false", audit.NewValuesJson);
    }

    [Fact]
    public async Task GetById_IsScopedToEmployee()
    {
        var owner = _harness.AddEmployee();
        var other = _harness.AddEmployee();

        var created = await _harness.Service.CreateAsync(
            owner.Id,
            EmployeeBankAccountHarness.CreateDto(
                bankName: "Owner Bank",
                accountNumber: "1111"));

        Assert.True(created.Success, created.Message);

        var result = await _harness.Service.GetByIdAsync(
            other.Id,
            created.Data!.Id);

        Assert.False(result.Success);
        Assert.Equal("Bank account not found.", result.Message);
    }

    [Fact]
    public async Task Update_IsScopedToEmployee()
    {
        var owner = _harness.AddEmployee();
        var other = _harness.AddEmployee();

        var created = await _harness.Service.CreateAsync(
            owner.Id,
            EmployeeBankAccountHarness.CreateDto(
                bankName: "Owner Bank",
                accountNumber: "1111"));

        Assert.True(created.Success, created.Message);

        var result = await _harness.Service.UpdateAsync(
            other.Id,
            created.Data!.Id,
            EmployeeBankAccountHarness.UpdateDto());

        Assert.False(result.Success);
        Assert.Equal("Bank account not found.", result.Message);
    }

    [Fact]
    public async Task GetMyBankAccounts_UsesOwnerAndMasksSensitiveValues()
    {
        var owner = _harness.AddEmployee("Owner Employee", "bank-owner");
        var other = _harness.AddEmployee("Other Employee", "bank-other");

        _harness.EmployeeQueries.MapUser("bank-owner", owner);
        _harness.EmployeeQueries.MapUser("bank-other", other);

        var ownerAccount = await _harness.Service.CreateAsync(
            owner.Id,
            EmployeeBankAccountHarness.CreateDto(
                bankName: "Owner Bank",
                accountNumber: "1111222233334444",
                iban: "JO94CBJO0010000000000131000302"));

        var otherAccount = await _harness.Service.CreateAsync(
            other.Id,
            EmployeeBankAccountHarness.CreateDto(
                bankName: "Other Bank",
                accountNumber: "9999888877776666"));

        Assert.True(ownerAccount.Success, ownerAccount.Message);
        Assert.True(otherAccount.Success, otherAccount.Message);

        var result = await _harness.Service
            .GetMyBankAccountsAsync("bank-owner");

        Assert.True(result.Success, result.Message);

        var account = Assert.Single(result.Data!);
        Assert.Equal(ownerAccount.Data!.Id, account.Id);
        Assert.Equal("Owner Bank", account.BankName);
        Assert.NotEqual(
            "1111222233334444",
            account.MaskedAccountNumber);
        Assert.EndsWith("4444", account.MaskedAccountNumber);
        Assert.DoesNotContain("JO94CBJO", account.MaskedIban);
        Assert.EndsWith("0302", account.MaskedIban);
    }

    [Fact]
    public async Task GetMyBankAccounts_UnknownUser_Fails()
    {
        var result = await _harness.Service
            .GetMyBankAccountsAsync("missing-user");

        Assert.False(result.Success);
        Assert.Equal(
            "Employee profile not found.",
            result.Message);
    }

    // =========================================================
    // Management response masking
    // =========================================================

    [Fact]
    public async Task ManagementResponses_AlwaysReturnMaskedIdentifiers()
    {
        var employee = _harness.AddEmployee();

        const string accountNumber = "1111222233334444";
        const string iban = "JO94CBJO0010000000000131000302";

        var created = await _harness.Service.CreateAsync(
            employee.Id,
            EmployeeBankAccountHarness.CreateDto(
                accountNumber: accountNumber,
                iban: iban));

        Assert.True(created.Success, created.Message);
        AssertMasked(created.Data!, accountNumber, iban);

        var details = await _harness.Service.GetByIdAsync(
            employee.Id,
            created.Data!.Id);

        Assert.True(details.Success, details.Message);
        AssertMasked(details.Data!, accountNumber, iban);

        var list = await _harness.Service.GetByEmployeeIdAsync(
            employee.Id);

        Assert.True(list.Success, list.Message);
        AssertMasked(Assert.Single(list.Data!), accountNumber, iban);

        var updated = await _harness.Service.UpdateAsync(
            employee.Id,
            created.Data.Id,
            EmployeeBankAccountHarness.UpdateDto(
                accountNumber: "5555666677778888",
                iban: "JO94CBJO0010000000000131000999"));

        Assert.True(updated.Success, updated.Message);
        AssertMasked(
            updated.Data!,
            "5555666677778888",
            "JO94CBJO0010000000000131000999");

        var primary = await _harness.Service.SetPrimaryAsync(
            employee.Id,
            created.Data.Id);

        Assert.True(primary.Success, primary.Message);
        AssertMasked(
            primary.Data!,
            "5555666677778888",
            "JO94CBJO0010000000000131000999");
    }

    private static void AssertMasked(
        EmployeeBankAccountDto account,
        string rawAccountNumber,
        string rawIban)
    {
        Assert.NotEqual(rawAccountNumber, account.AccountNumber);
        Assert.NotEqual(rawIban, account.IBAN);
        Assert.StartsWith("*", account.AccountNumber);
        Assert.EndsWith(
            rawAccountNumber[^4..],
            account.AccountNumber);
        Assert.NotNull(account.IBAN);
        Assert.StartsWith("*", account.IBAN);
        Assert.EndsWith(rawIban[^4..], account.IBAN);
    }

    // =========================================================
    // Update semantics (RemoveIban / account number preserve)
    // =========================================================

    [Fact]
    public async Task Update_BlankAccountNumberAndIban_PreservesStoredValues()
    {
        var employee = _harness.AddEmployee();

        var created = await _harness.Service.CreateAsync(
            employee.Id,
            EmployeeBankAccountHarness.CreateDto(
                accountNumber: "1234567890",
                iban: "JO94CBJO0010000000000131000302"));

        Assert.True(created.Success, created.Message);

        var result = await _harness.Service.UpdateAsync(
            employee.Id,
            created.Data!.Id,
            EmployeeBankAccountHarness.UpdateDto(
                bankName: "Renamed Bank",
                accountNumber: null,
                iban: null));

        Assert.True(result.Success, result.Message);

        var persisted = await _harness.Context.EmployeeBankAccounts
            .AsNoTracking()
            .SingleAsync(x => x.Id == created.Data.Id);

        Assert.Equal("1234567890", persisted.AccountNumber);
        Assert.Equal(
            "JO94CBJO0010000000000131000302",
            persisted.IBAN);
        Assert.Equal("Renamed Bank", persisted.BankName);
    }

    [Fact]
    public async Task Update_NonEmptyValues_ReplaceStoredValues()
    {
        var employee = _harness.AddEmployee();

        var created = await _harness.Service.CreateAsync(
            employee.Id,
            EmployeeBankAccountHarness.CreateDto(
                accountNumber: "1234567890",
                iban: "JO94CBJO0010000000000131000302"));

        Assert.True(created.Success, created.Message);

        var result = await _harness.Service.UpdateAsync(
            employee.Id,
            created.Data!.Id,
            EmployeeBankAccountHarness.UpdateDto(
                accountNumber: "5555666677778888",
                iban: "JO94CBJO0010000000000131000999"));

        Assert.True(result.Success, result.Message);

        var persisted = await _harness.Context.EmployeeBankAccounts
            .AsNoTracking()
            .SingleAsync(x => x.Id == created.Data.Id);

        Assert.Equal("5555666677778888", persisted.AccountNumber);
        Assert.Equal(
            "JO94CBJO0010000000000131000999",
            persisted.IBAN);
    }

    [Fact]
    public async Task Update_RemoveIbanTrue_ClearsIban()
    {
        var employee = _harness.AddEmployee();

        var created = await _harness.Service.CreateAsync(
            employee.Id,
            EmployeeBankAccountHarness.CreateDto(
                accountNumber: "1234567890",
                iban: "JO94CBJO0010000000000131000302"));

        Assert.True(created.Success, created.Message);

        var result = await _harness.Service.UpdateAsync(
            employee.Id,
            created.Data!.Id,
            EmployeeBankAccountHarness.UpdateDto(
                accountNumber: null,
                iban: "JO94CBJO0010000000000131009999",
                removeIban: true));

        Assert.True(result.Success, result.Message);

        var persisted = await _harness.Context.EmployeeBankAccounts
            .AsNoTracking()
            .SingleAsync(x => x.Id == created.Data.Id);

        Assert.Null(persisted.IBAN);
        // RemoveIban must not touch the account number.
        Assert.Equal("1234567890", persisted.AccountNumber);
    }

    [Fact]
    public async Task Update_MaskedEchoFromClient_DoesNotOverwriteStoredIdentifiers()
    {
        var employee = _harness.AddEmployee();

        var created = await _harness.Service.CreateAsync(
            employee.Id,
            EmployeeBankAccountHarness.CreateDto(
                accountNumber: "1234567890",
                iban: "JO94CBJO0010000000000131000302"));

        Assert.True(created.Success, created.Message);

        // Simulate a client that re-sends the masked values it received.
        var result = await _harness.Service.UpdateAsync(
            employee.Id,
            created.Data!.Id,
            EmployeeBankAccountHarness.UpdateDto(
                accountNumber: created.Data.AccountNumber,
                iban: created.Data.IBAN));

        Assert.True(result.Success, result.Message);

        var persisted = await _harness.Context.EmployeeBankAccounts
            .AsNoTracking()
            .SingleAsync(x => x.Id == created.Data.Id);

        Assert.Equal("1234567890", persisted.AccountNumber);
        Assert.Equal(
            "JO94CBJO0010000000000131000302",
            persisted.IBAN);
    }

    // =========================================================
    // Audit payloads never carry raw identifiers
    // =========================================================

    [Fact]
    public async Task CreateUpdateDelete_AuditPayloads_DoNotContainRawIdentifiers()
    {
        var employee = _harness.AddEmployee();

        const string rawAccount = "1111222233334444";
        const string rawIban = "JO94CBJO0010000000000131000302";

        var created = await _harness.Service.CreateAsync(
            employee.Id,
            EmployeeBankAccountHarness.CreateDto(
                accountNumber: rawAccount,
                iban: rawIban));

        Assert.True(created.Success, created.Message);

        var updated = await _harness.Service.UpdateAsync(
            employee.Id,
            created.Data!.Id,
            EmployeeBankAccountHarness.UpdateDto(
                accountNumber: "5555666677778888",
                iban: "JO94CBJO0010000000000131000999"));

        Assert.True(updated.Success, updated.Message);

        var deleted = await _harness.Service.DeleteAsync(
            employee.Id,
            created.Data.Id);

        Assert.True(deleted.Success, deleted.Message);

        Assert.NotEmpty(_harness.Audit.Calls);

        foreach (var call in _harness.Audit.Calls)
        {
            Assert.DoesNotContain(
                rawAccount,
                call.NewValuesJson ?? string.Empty);
            Assert.DoesNotContain(
                rawIban,
                call.NewValuesJson ?? string.Empty);
            Assert.DoesNotContain(
                rawAccount,
                call.OldValuesJson ?? string.Empty);
            Assert.DoesNotContain(
                rawIban,
                call.OldValuesJson ?? string.Empty);
        }
    }
}
