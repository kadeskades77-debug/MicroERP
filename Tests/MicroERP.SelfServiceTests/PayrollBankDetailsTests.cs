using System.Reflection;
using System.Security.Claims;
using AutoMapper;
using Micro_ERP.Controllers.Auth;
using Micro_ERP.Controllers.EmployeeControllers;
using Micro_ERP.Filters;
using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Authorization.Providers;
using MicroERP.Application.Common.Excel.Interfaces;
using MicroERP.Application.Common.Excel.Models;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Payrolls.Interfaces;
using MicroERP.Application.Features.Payrolls.Reports.DTOs;
using MicroERP.Application.Features.Payrolls.Reports.Interfaces;
using MicroERP.Application.Features.Payrolls.Reports.Mappers;
using MicroERP.Application.Features.Payrolls.Reports.Queries;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Entities.Payrolls;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;
using MicroERP.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Infrastructure;
using Xunit;
using PayrollPeriodDto =
    MicroERP.Application.Features.Payrolls.DTOs.PayrollPeriodDto;

namespace MicroERP.SelfServiceTests;

/// <summary>
/// Payroll reports stay behind HR.Payroll.View, but bank identifiers are
/// masked by default. Full values require the dedicated
/// HR.Payroll.BankDetails.View / .Export permissions.
/// </summary>
public sealed class PayrollBankDetailsMaskingTests : IDisposable
{
    private const string RawAccount = "1111222233334444";
    private const string RawIban = "JO94CBJO0010000000000131000302";

    private readonly ApplicationDbContext _context;
    private readonly PayrollReportQueries _queries;

    public PayrollBankDetailsMaskingTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"payroll-bank-mask-{Guid.NewGuid()}")
            .Options;

        _context = new ApplicationDbContext(options);

        IMapper mapper = new MapperConfiguration(
                cfg => cfg.AddProfile<PayrollReportProfile>())
            .CreateMapper();

        _queries = new PayrollReportQueries(_context, mapper);
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private Payroll SeedPayroll()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];

        var department = new Department
        {
            Code = "D" + suffix,
            NameAr = "Department " + suffix,
            NameEn = "Department " + suffix,
        };

        var user = new ApplicationUser
        {
            Id = "user-" + suffix,
            UserName = "user-" + suffix,
            FullName = "Payroll Employee",
        };

        var employee = new Employee
        {
            Phone = "0500000000",
            Salary = 10000m,
            HireDate = new DateTime(2024, 1, 1),
            UserId = user.Id,
            User = user,
            Department = department,
        };

        var period = new PayrollPeriod
        {
            Year = 2026,
            Month = 11,
            Status = PayrollPeriodStatus.Open,
            StartDate = new DateOnly(2026, 11, 1),
            EndDate = new DateOnly(2026, 11, 28),
        };

        var payroll = new Payroll
        {
            Employee = employee,
            PayrollPeriod = period,
            Status = PayrollStatus.Paid,
            GrossSalary = 1000m,
            TotalAllowances = 0m,
            TotalOvertime = 0m,
            TotalDeductions = 200m,
            NetSalary = 800m,
            BankName = "Test Bank",
            BankAccountNumber = RawAccount,
            IBAN = RawIban,
        };

        _context.Payrolls.Add(payroll);
        _context.SaveChanges();

        return payroll;
    }

    [Fact]
    public async Task GetPayrollDetails_Default_MasksBankIdentifiers()
    {
        var payroll = SeedPayroll();

        var result = await _queries.GetPayrollDetailsAsync(
            new PayrollDetailsFilterDto { PayrollId = payroll.Id });

        Assert.True(result.Success, result.Message);
        Assert.NotEqual(RawAccount, result.Data!.BankAccountNumber);
        Assert.NotEqual(RawIban, result.Data.IBAN);
        Assert.EndsWith("4444", result.Data.BankAccountNumber);
        Assert.EndsWith("0302", result.Data.IBAN);
    }

    [Fact]
    public async Task GetPayrollDetails_WithPermission_ReturnsFullValues()
    {
        var payroll = SeedPayroll();

        var result = await _queries.GetPayrollDetailsAsync(
            new PayrollDetailsFilterDto { PayrollId = payroll.Id },
            includeBankDetails: true);

        Assert.True(result.Success, result.Message);
        Assert.Equal(RawAccount, result.Data!.BankAccountNumber);
        Assert.Equal(RawIban, result.Data.IBAN);
    }

    [Fact]
    public async Task GetBankTransferReport_Default_MasksAndPermissionReturnsFullValues()
    {
        var payroll = SeedPayroll();

        var masked = await _queries.GetBankTransferReportAsync(
            new BankTransferReportFilterDto
            {
                PayrollPeriodId = payroll.PayrollPeriodId
            });

        Assert.True(masked.Success, masked.Message);
        var maskedEmployee = Assert.Single(masked.Data!.Employees);
        Assert.NotEqual(RawAccount, maskedEmployee.AccountNumber);
        Assert.NotEqual(RawIban, maskedEmployee.IBAN);

        var full = await _queries.GetBankTransferReportAsync(
            new BankTransferReportFilterDto
            {
                PayrollPeriodId = payroll.PayrollPeriodId
            },
            includeBankDetails: true);

        Assert.True(full.Success, full.Message);
        var fullEmployee = Assert.Single(full.Data!.Employees);
        Assert.Equal(RawAccount, fullEmployee.AccountNumber);
        Assert.Equal(RawIban, fullEmployee.IBAN);
    }

    [Fact]
    public async Task GetEmployeePayslip_Default_MasksAndPermissionReturnsFullValues()
    {
        var payroll = SeedPayroll();

        var masked = await _queries.GetEmployeePayslipAsync(payroll.Id);

        Assert.True(masked.Success, masked.Message);
        Assert.NotEqual(RawAccount, masked.Data!.BankAccountNumber);
        Assert.NotEqual(RawIban, masked.Data.IBAN);

        var full = await _queries.GetEmployeePayslipAsync(
            payroll.Id,
            includeBankDetails: true);

        Assert.True(full.Success, full.Message);
        Assert.Equal(RawAccount, full.Data!.BankAccountNumber);
        Assert.Equal(RawIban, full.Data.IBAN);
    }

    [Fact]
    public async Task MaskedReads_DoNotChangeThePayrollSnapshot()
    {
        var payroll = SeedPayroll();

        await _queries.GetPayrollDetailsAsync(
            new PayrollDetailsFilterDto { PayrollId = payroll.Id });

        await _queries.GetBankTransferReportAsync(
            new BankTransferReportFilterDto
            {
                PayrollPeriodId = payroll.PayrollPeriodId
            });

        await _queries.GetEmployeePayslipAsync(payroll.Id);

        var persisted = await _context.Payrolls
            .AsNoTracking()
            .SingleAsync(x => x.Id == payroll.Id);

        Assert.Equal(RawAccount, persisted.BankAccountNumber);
        Assert.Equal(RawIban, persisted.IBAN);
        Assert.Equal("Test Bank", persisted.BankName);
    }
}

/// <summary>
/// Excel/PDF services must forward the caller's permission decision to the
/// query layer; the query is the single place that masks.
/// </summary>
public sealed class PayrollBankDetailsExportFlagTests
{
    [Fact]
    public async Task BankTransferExcel_MaskedByDefault_AndFullWhenRequested()
    {
        var queries = new RecordingPayrollReportQueries();
        var excel = new CapturingExcelExportService();
        var service = new PayrollExcelExportService(
            queries,
            excel,
            payrollQueries: null!);

        await service.ExportBankTransferReportAsync(
            new BankTransferReportFilterDto { PayrollPeriodId = 1 });

        Assert.False(queries.BankTransferIncludeBankDetails);
        var maskedRow = Assert.Single(excel.LastSheet!.Rows);
        Assert.NotEqual(
            RecordingPayrollReportQueries.RawAccount,
            maskedRow.Values[2] as string);
        Assert.NotEqual(
            RecordingPayrollReportQueries.RawIban,
            maskedRow.Values[3] as string);

        await service.ExportBankTransferReportAsync(
            new BankTransferReportFilterDto { PayrollPeriodId = 1 },
            includeBankDetails: true);

        Assert.True(queries.BankTransferIncludeBankDetails);
        var fullRow = Assert.Single(excel.LastSheet!.Rows);
        Assert.Equal(
            RecordingPayrollReportQueries.RawAccount,
            fullRow.Values[2] as string);
        Assert.Equal(
            RecordingPayrollReportQueries.RawIban,
            fullRow.Values[3] as string);
    }

    [Fact]
    public async Task BankTransferPdf_ForwardsIncludeBankDetails()
    {
        var queries = new RecordingPayrollReportQueries();
        var service = new BankTransferPdfService(queries);
        QuestPDF.Settings.License = LicenseType.Community;

        var bytes = await service.GenerateAsync(
            new BankTransferReportFilterDto { PayrollPeriodId = 1 });

        Assert.False(queries.BankTransferIncludeBankDetails);
        Assert.NotEmpty(bytes);

        bytes = await service.GenerateAsync(
            new BankTransferReportFilterDto { PayrollPeriodId = 1 },
            includeBankDetails: true);

        Assert.True(queries.BankTransferIncludeBankDetails);
        Assert.NotEmpty(bytes);
    }

    [Fact]
    public async Task PayrollDetailsPdf_ForwardsIncludeBankDetails()
    {
        var queries = new RecordingPayrollReportQueries();
        var service = new PayrollDetailsPdfService(queries);
        QuestPDF.Settings.License = LicenseType.Community;

        var bytes = await service.GenerateAsync(
            new PayrollDetailsFilterDto { PayrollId = 1 });

        Assert.False(queries.DetailsIncludeBankDetails);
        Assert.NotEmpty(bytes);

        bytes = await service.GenerateAsync(
            new PayrollDetailsFilterDto { PayrollId = 1 },
            includeBankDetails: true);

        Assert.True(queries.DetailsIncludeBankDetails);
        Assert.NotEmpty(bytes);
    }

    [Fact]
    public async Task EmployeePayslipPdf_ForwardsIncludeBankDetails()
    {
        var queries = new RecordingPayrollReportQueries();
        var service = new EmployeePayslipPdfService(queries);
        QuestPDF.Settings.License = LicenseType.Community;

        var bytes = await service.GenerateAsync(1);

        Assert.False(queries.PayslipIncludeBankDetails);
        Assert.NotEmpty(bytes);

        bytes = await service.GenerateAsync(
            1,
            includeBankDetails: true);

        Assert.True(queries.PayslipIncludeBankDetails);
        Assert.NotEmpty(bytes);
    }
}

/// <summary>
/// View permission authorizes on-screen full values; Export permission
/// independently authorizes full values in files. Every full-value access
/// writes a value-free audit event.
/// </summary>
public sealed class PayrollReportsControllerBankDetailsTests
{
    private const string RawAccount = RecordingPayrollReportQueries.RawAccount;
    private const string RawIban = RecordingPayrollReportQueries.RawIban;

    private static PayrollReportsController BuildController(
        IPayrollReportQueries queries,
        IAuthorizationService authorization,
        IAuditService audit,
        IPayrollExcelExportService? excel = null,
        IBankTransferPdfService? bankTransferPdf = null,
        IPayrollDetailsPdfService? detailsPdf = null,
        IEmployeePayslipPdfService? payslipPdf = null)
    {
        var controller = new PayrollReportsController(
            queries,
            excel!,
            payroll: new StubPayrollQueries(),
            payslipPdf!,
            payrollSummaryPdfService: null!,
            payrollStatisticsPdfService: null!,
            detailsPdf!,
            employeePayrollHistoryPdf: null!,
            adjustmentPdf: null!,
            trendPdfService: null!,
            reconciliationPdfService: null!,
            comparisonPdfService: null!,
            attendanceDeductionPdf: null!,
            bankTransferPdf!,
            payrollRecordsPdf: null!,
            bulkPayslipPdf: null!,
            authorization,
            audit);

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext()
        };

        return controller;
    }

    [Fact]
    public async Task GetDetails_WithViewPermission_ReturnsFullValuesAndAuditsRead()
    {
        var queries = new RecordingPayrollReportQueries();
        var audit = new CapturingAuditService();
        var auth = new FakeAuthorizationService(
            HRPermissions.PayrollBankDetails.View);

        var controller = BuildController(queries, auth, audit);

        var action = await controller.GetDetails(
            new PayrollDetailsFilterDto { PayrollId = 5 },
            CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(action);
        var payload = Assert.IsType<Result<PayrollDetailsDto>>(ok.Value);
        Assert.Equal(RawAccount, payload.Data!.BankAccountNumber);

        var entry = Assert.Single(audit.Calls);
        Assert.Equal("Read", entry.Action);
        Assert.Equal("PayrollBankDetails", entry.EntityName);
        Assert.DoesNotContain(RawAccount, entry.NewValuesJson!);
        Assert.DoesNotContain(RawIban, entry.NewValuesJson!);
    }

    [Fact]
    public async Task GetDetails_WithoutPermission_MasksAndDoesNotAudit()
    {
        var queries = new RecordingPayrollReportQueries();
        var audit = new CapturingAuditService();
        var auth = new FakeAuthorizationService();

        var controller = BuildController(queries, auth, audit);

        var action = await controller.GetDetails(
            new PayrollDetailsFilterDto { PayrollId = 5 },
            CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(action);
        var payload = Assert.IsType<Result<PayrollDetailsDto>>(ok.Value);
        Assert.NotEqual(RawAccount, payload.Data!.BankAccountNumber);
        Assert.NotEqual(RawIban, payload.Data.IBAN);
        Assert.Empty(audit.Calls);
    }

    [Fact]
    public async Task GetBankTransferReport_WithViewPermission_ReturnsFullValues()
    {
        var queries = new RecordingPayrollReportQueries();
        var audit = new CapturingAuditService();
        var auth = new FakeAuthorizationService(
            HRPermissions.PayrollBankDetails.View);

        var controller = BuildController(queries, auth, audit);

        var action = await controller.GetBankTransferReport(
            new BankTransferReportFilterDto { PayrollPeriodId = 1 },
            CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(action);
        var payload = Assert.IsType<Result<BankTransferReportDto>>(ok.Value);
        Assert.Equal(RawAccount, Assert.Single(payload.Data!.Employees).AccountNumber);
        Assert.Single(audit.Calls);
    }

    [Fact]
    public async Task GetEmployeePayslip_WithoutPermission_Masks()
    {
        var queries = new RecordingPayrollReportQueries();
        var audit = new CapturingAuditService();
        var auth = new FakeAuthorizationService();

        var controller = BuildController(queries, auth, audit);

        var action = await controller.GetEmployeePayslip(
            1,
            CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(action);
        var payload = Assert.IsType<Result<EmployeePayslipDto>>(ok.Value);
        Assert.NotEqual(RawAccount, payload.Data!.BankAccountNumber);
        Assert.NotEqual(RawIban, payload.Data.IBAN);
        Assert.Empty(audit.Calls);
    }

    [Fact]
    public async Task ExportBankTransfer_ViewPermissionAlone_DoesNotRevealFullValues()
    {
        var queries = new RecordingPayrollReportQueries();
        var audit = new CapturingAuditService();
        var excelOutput = new CapturingExcelExportService();
        var excel = new PayrollExcelExportService(
            queries,
            excelOutput,
            payrollQueries: null!);

        var auth = new FakeAuthorizationService(
            HRPermissions.PayrollBankDetails.View);

        var controller = BuildController(
            queries,
            auth,
            audit,
            excel: excel);

        var action = await controller.ExportBankTransfer(
            new BankTransferReportFilterDto { PayrollPeriodId = 1 },
            CancellationToken.None);

        var file = Assert.IsType<FileContentResult>(action);
        Assert.NotEmpty(file.FileContents);
        Assert.False(queries.BankTransferIncludeBankDetails);

        var row = Assert.Single(excelOutput.LastSheet!.Rows);
        Assert.NotEqual(RawAccount, row.Values[2] as string);
        Assert.Empty(audit.Calls);
    }

    [Fact]
    public async Task ExportBankTransfer_WithExportPermission_RevealsAndAuditsExport()
    {
        var queries = new RecordingPayrollReportQueries();
        var audit = new CapturingAuditService();
        var excelOutput = new CapturingExcelExportService();
        var excel = new PayrollExcelExportService(
            queries,
            excelOutput,
            payrollQueries: null!);

        var auth = new FakeAuthorizationService(
            HRPermissions.PayrollBankDetails.Export);

        var controller = BuildController(
            queries,
            auth,
            audit,
            excel: excel);

        var action = await controller.ExportBankTransfer(
            new BankTransferReportFilterDto { PayrollPeriodId = 1 },
            CancellationToken.None);

        Assert.IsType<FileContentResult>(action);
        Assert.True(queries.BankTransferIncludeBankDetails);

        var row = Assert.Single(excelOutput.LastSheet!.Rows);
        Assert.Equal(RawAccount, row.Values[2] as string);

        var entry = Assert.Single(audit.Calls);
        Assert.Equal("Export", entry.Action);
        Assert.Equal("PayrollBankDetails", entry.EntityName);
        Assert.DoesNotContain(RawAccount, entry.NewValuesJson!);
    }

    [Fact]
    public async Task ExportPdfEndpoints_RequireExportPermissionIndependently()
    {
        var queries = new RecordingPayrollReportQueries();
        var audit = new CapturingAuditService();
        var bankPdf = new RecordingBankTransferPdf();
        var detailsPdf = new RecordingPayrollDetailsPdf();
        var payslipPdf = new RecordingPayslipPdf();

        // View alone must not unlock PDF exports.
        var auth = new FakeAuthorizationService(
            HRPermissions.PayrollBankDetails.View);

        var controller = BuildController(
            queries,
            auth,
            audit,
            bankTransferPdf: bankPdf,
            detailsPdf: detailsPdf,
            payslipPdf: payslipPdf);

        await controller.ExportBankTransferPdf(
            new BankTransferReportFilterDto { PayrollPeriodId = 1 },
            CancellationToken.None);
        await controller.ExportPayrollDetailsPdf(
            new PayrollDetailsFilterDto { PayrollId = 1 },
            CancellationToken.None);
        await controller.ExportPayslipPdf(1, CancellationToken.None);

        Assert.False(bankPdf.IncludeBankDetails);
        Assert.False(detailsPdf.IncludeBankDetails);
        Assert.False(payslipPdf.IncludeBankDetails);
        Assert.Empty(audit.Calls);

        // Export independently unlocks all file exports.
        auth = new FakeAuthorizationService(
            HRPermissions.PayrollBankDetails.Export);
        audit = new CapturingAuditService();

        controller = BuildController(
            queries,
            auth,
            audit,
            bankTransferPdf: bankPdf,
            detailsPdf: detailsPdf,
            payslipPdf: payslipPdf);

        await controller.ExportBankTransferPdf(
            new BankTransferReportFilterDto { PayrollPeriodId = 1 },
            CancellationToken.None);
        await controller.ExportPayrollDetailsPdf(
            new PayrollDetailsFilterDto { PayrollId = 1 },
            CancellationToken.None);
        await controller.ExportPayslipPdf(1, CancellationToken.None);

        Assert.True(bankPdf.IncludeBankDetails);
        Assert.True(detailsPdf.IncludeBankDetails);
        Assert.True(payslipPdf.IncludeBankDetails);
        Assert.Equal(3, audit.Calls.Count);
        Assert.All(audit.Calls, x => Assert.Equal("Export", x.Action));
        Assert.All(
            audit.Calls,
            x => Assert.DoesNotContain(RawAccount, x.NewValuesJson!));
    }
}

public sealed class PayrollBankDetailContractTests
{
    [Fact]
    public void PermissionConstants_MatchExpectedKeys()
    {
        Assert.Equal(
            "HR.Payroll.BankDetails.View",
            HRPermissions.PayrollBankDetails.View);
        Assert.Equal(
            "HR.Payroll.BankDetails.Export",
            HRPermissions.PayrollBankDetails.Export);
    }

    [Fact]
    public void Provider_RegistersBothPermissionsUnderNewGroup()
    {
        var provider = new HRDefinitionProvider();

        var group = Assert.Single(
            provider.Groups,
            x => x.Key == "BankDetails");

        Assert.Equal("Bank Details", group.Name);

        var permissions = provider.GetPermissions()
            .Where(x => x.GroupKey == "BankDetails")
            .ToList();

        Assert.Equal(2, permissions.Count);
        Assert.Contains(
            permissions,
            x => x.Key == HRPermissions.PayrollBankDetails.View);
        Assert.Contains(
            permissions,
            x => x.Key == HRPermissions.PayrollBankDetails.Export);

        // Existing payroll view permission remains the report gate.
        Assert.Contains(
            provider.GetPermissions(),
            x => x.Key == HRPermissions.Payroll.View);
    }

    [Theory]
    [InlineData(
        typeof(EmployeeBankAccountsController),
        null)]
    [InlineData(
        typeof(MyEmployeeController),
        nameof(MyEmployeeController.GetMyBankAccounts))]
    [InlineData(
        typeof(MyEmployeeController),
        nameof(MyEmployeeController.GetMyPayslip))]
    [InlineData(
        typeof(MyEmployeeController),
        nameof(MyEmployeeController.DownloadMyPayslipPdf))]
    [InlineData(
        typeof(PayrollReportsController),
        nameof(PayrollReportsController.GetDetails))]
    [InlineData(
        typeof(PayrollReportsController),
        nameof(PayrollReportsController.GetBankTransferReport))]
    [InlineData(
        typeof(PayrollReportsController),
        nameof(PayrollReportsController.GetEmployeePayslip))]
    [InlineData(
        typeof(PayrollReportsController),
        nameof(PayrollReportsController.ExportBankTransfer))]
    [InlineData(
        typeof(PayrollReportsController),
        nameof(PayrollReportsController.ExportBankTransferPdf))]
    [InlineData(
        typeof(PayrollReportsController),
        nameof(PayrollReportsController.ExportPayrollDetailsPdf))]
    [InlineData(
        typeof(PayrollReportsController),
        nameof(PayrollReportsController.ExportPayslipPdf))]
    public void SensitiveEndpoints_CarryNoStore(
        Type controllerType,
        string? actionName)
    {
        var member =
            actionName is null
                ? (MemberInfo)controllerType
                : controllerType.GetMethod(actionName)!;

        Assert.NotNull(member.GetCustomAttribute<NoStoreAttribute>());
    }
}

// =========================================================
// Test doubles
// =========================================================

internal sealed class RecordingPayrollReportQueries
    : IPayrollReportQueries
{
    public const string RawAccount = "1111222233334444";
    public const string RawIban = "JO94CBJO0010000000000131000302";

    public bool DetailsIncludeBankDetails { get; private set; }

    public bool BankTransferIncludeBankDetails { get; private set; }

    public bool PayslipIncludeBankDetails { get; private set; }

    public Task<Result<PayrollDetailsDto>> GetPayrollDetailsAsync(
        PayrollDetailsFilterDto filter,
        CancellationToken cancellationToken = default,
        bool includeBankDetails = false)
    {
        DetailsIncludeBankDetails = includeBankDetails;

        return Task.FromResult(
            Result<PayrollDetailsDto>.Succeeded(new PayrollDetailsDto
            {
                PayrollId = filter.PayrollId,
                EmployeeId = 1,
                EmployeeName = "Employee",
                Department = "Department",
                Period = "11/2026",
                Status = PayrollStatus.Paid,
                BankName = "Test Bank",
                BankAccountNumber =
                    includeBankDetails
                        ? RawAccount
                        : MicroERP.Application.Common.Utils
                            .SensitiveValueMasker.Mask(RawAccount),
                IBAN =
                    includeBankDetails
                        ? RawIban
                        : MicroERP.Application.Common.Utils
                            .SensitiveValueMasker.Mask(RawIban),
                Items =
                [
                    new PayrollItemDetailsDto
                    {
                        SalaryComponentId = 1,
                        ComponentName = "Basic",
                        Type = SalaryComponentType.Basic,
                        Amount = 800m
                    }
                ]
            }));
    }

    public Task<Result<BankTransferReportDto>> GetBankTransferReportAsync(
        BankTransferReportFilterDto filter,
        CancellationToken cancellationToken = default,
        bool includeBankDetails = false)
    {
        BankTransferIncludeBankDetails = includeBankDetails;

        return Task.FromResult(
            Result<BankTransferReportDto>.Succeeded(
                new BankTransferReportDto
                {
                    PayrollPeriodId = filter.PayrollPeriodId,
                    Period = "11/2026",
                    EmployeesCount = 1,
                    TotalTransferAmount = 800m,
                    Employees =
                    [
                        new BankTransferEmployeeDto
                        {
                            PayrollId = 1,
                            EmployeeId = 1,
                            EmployeeName = "Employee",
                            BankName = "Test Bank",
                            AccountNumber =
                                includeBankDetails
                                    ? RawAccount
                                    : MicroERP.Application.Common.Utils
                                        .SensitiveValueMasker.Mask(
                                            RawAccount),
                            IBAN =
                                includeBankDetails
                                    ? RawIban
                                    : MicroERP.Application.Common.Utils
                                        .SensitiveValueMasker.Mask(
                                            RawIban),
                            Amount = 800m,
                            Status = PayrollStatus.Paid
                        }
                    ]
                }));
    }

    public Task<Result<EmployeePayslipDto>> GetEmployeePayslipAsync(
        int payrollId,
        CancellationToken cancellationToken = default,
        bool includeBankDetails = false)
    {
        PayslipIncludeBankDetails = includeBankDetails;

        return Task.FromResult(
            Result<EmployeePayslipDto>.Succeeded(
                new EmployeePayslipDto
                {
                    PayrollId = payrollId,
                    EmployeeId = 1,
                    EmployeeName = "Employee",
                    Department = "Department",
                    Year = 2026,
                    Month = 11,
                    StartDate = new DateOnly(2026, 11, 1),
                    EndDate = new DateOnly(2026, 11, 28),
                    GrossSalary = 1000m,
                    TotalDeductions = 200m,
                    NetSalary = 800m,
                    Status = PayrollStatus.Paid,
                    BankName = "Test Bank",
                    BankAccountNumber =
                        includeBankDetails
                            ? RawAccount
                            : MicroERP.Application.Common.Utils
                                .SensitiveValueMasker.Mask(RawAccount),
                    IBAN =
                        includeBankDetails
                            ? RawIban
                            : MicroERP.Application.Common.Utils
                                .SensitiveValueMasker.Mask(RawIban),
                    Items = []
                }));
    }

    public Task<Result<PayrollSummaryReportDto>> GetPayrollSummaryAsync(
        PayrollSummaryFilterDto filter,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<Result<List<PayrollTrendDto>>> GetPayrollTrendAsync(
        PayrollTrendFilterDto filter,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<Result<EmployeePayrollHistoryResultDto>>
        GetEmployeePayrollHistoryAsync(
            EmployeePayrollHistoryFilterDto filter,
            CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<Result<PayrollStatisticsDto>> GetPayrollStatisticsAsync(
        PayrollStatisticsFilterDto filter,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<Result<List<SalaryComponentReportDto>>>
        GetSalaryComponentReportAsync(
            SalaryComponentReportFilterDto filter,
            CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<Result<List<AttendanceDeductionReportDto>>>
        GetAttendanceDeductionReportAsync(
            AttendanceDeductionReportFilterDto filter,
            CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<Result<List<AdjustmentReportDto>>>
        GetAdjustmentReportAsync(
            AdjustmentReportFilterDto filter,
            CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<Result<PayrollReconciliationResultDto>>
        GetPayrollReconciliationAsync(
            PayrollReconciliationFilterDto filter,
            CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<Result<PayrollComparisonResultDto>>
        GetPayrollComparisonAsync(
            PayrollComparisonFilterDto filter,
            CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}

internal sealed class StubPayrollQueries : IPayrollQueries
{
    public Task<Result<PayrollPeriodDto?>> GetPeriodByIdAsync(
        int id,
        CancellationToken cancellationToken) =>
        Task.FromResult(
            Result<PayrollPeriodDto?>.Succeeded(
                new PayrollPeriodDto
                {
                    Id = id,
                    Year = 2026,
                    Month = 11,
                    StartDate = new DateOnly(2026, 11, 1),
                    EndDate = new DateOnly(2026, 11, 28)
                }));

    public Task<Result<PagedResult<MicroERP.Application.Features.Payrolls.DTOs.PayrollListDto>>> GetPagedAsync(
        MicroERP.Application.Features.Payrolls.DTOs.PayrollFilterDto filter,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<Result<List<MicroERP.Application.Features.Payrolls.DTOs.PayrollListDto>>> GetAllAsync(
        MicroERP.Application.Features.Payrolls.DTOs.PayrollFilterDto filter,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<Result<List<PayrollPeriodDto>>> GetPeriodsAsync(
        CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<Result<List<MicroERP.Application.Features.Payrolls.DTOs.PayrollListDto>>> GetByPeriodAsync(
        int periodId,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<Result<MicroERP.Application.Features.Payrolls.DTOs.PayrollDetailsDto>>
        GetDetailsAsync(
            int payrollId,
            CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<Result<List<MicroERP.Application.Features.Payrolls.DTOs.PayrollListDto>>> GetByEmployeeAsync(
        int employeeId,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<Result<List<MicroERP.Application.Features.Payrolls.DTOs.PayrollListDto>>> GetPaidPayrollsAsync(
        CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<Result<MicroERP.Application.Features.Payrolls.DTOs.PayslipDto>>
        GetPayslipAsync(
            int payrollId,
            CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<MicroERP.Application.Features.Payrolls.DTOs.MyPayslipDto?>
        GetMyPayslipAsync(
            int employeeId,
            int payrollId,
            CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<List<MicroERP.Application.Features.Payrolls.DTOs.MyPayslipListItemDto>>
        GetMyPayslipsAsync(
            int employeeId,
            CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<Result<MicroERP.Application.Features.Payrolls.DTOs.PayrollValidationResultDto>>
        ValidatePeriodAsync(
            int periodId,
            CancellationToken cancellationToken) =>
        throw new NotSupportedException();
}

internal sealed class CapturingExcelExportService : IExcelExportService
{
    public ExcelSheetData? LastSheet { get; private set; }

    public byte[] Export(ExcelSheetData sheet)
    {
        LastSheet = sheet;
        return [1, 2, 3];
    }

    public byte[] Export(IEnumerable<ExcelSheetData> sheets)
    {
        LastSheet = sheets.Last();
        return [1, 2, 3];
    }
}

internal sealed class FakeAuthorizationService : IAuthorizationService
{
    private readonly HashSet<string> _allowed;

    public FakeAuthorizationService(params string[] allowed)
    {
        _allowed = new HashSet<string>(allowed, StringComparer.Ordinal);
    }

    public Task<AuthorizationResult> AuthorizeAsync(
        ClaimsPrincipal user,
        object? resource,
        IEnumerable<IAuthorizationRequirement> requirements) =>
        Task.FromResult(
            _allowed.Count > 0
                ? AuthorizationResult.Success()
                : AuthorizationResult.Failed());

    public Task<AuthorizationResult> AuthorizeAsync(
        ClaimsPrincipal user,
        object? resource,
        string policyName) =>
        Task.FromResult(
            _allowed.Contains(policyName)
                ? AuthorizationResult.Success()
                : AuthorizationResult.Failed());
}

internal sealed class RecordingBankTransferPdf : IBankTransferPdfService
{
    public bool IncludeBankDetails { get; private set; }

    public Task<byte[]> GenerateAsync(
        BankTransferReportFilterDto filter,
        CancellationToken cancellationToken = default,
        bool includeBankDetails = false)
    {
        IncludeBankDetails = includeBankDetails;
        return Task.FromResult(new byte[] { 1 });
    }
}

internal sealed class RecordingPayrollDetailsPdf : IPayrollDetailsPdfService
{
    public bool IncludeBankDetails { get; private set; }

    public Task<byte[]> GenerateAsync(
        PayrollDetailsFilterDto filter,
        CancellationToken cancellationToken = default,
        bool includeBankDetails = false)
    {
        IncludeBankDetails = includeBankDetails;
        return Task.FromResult(new byte[] { 1 });
    }
}

internal sealed class RecordingPayslipPdf : IEmployeePayslipPdfService
{
    public bool IncludeBankDetails { get; private set; }

    public Task<byte[]> GenerateAsync(
        int payrollId,
        CancellationToken cancellationToken = default,
        bool includeBankDetails = false)
    {
        IncludeBankDetails = includeBankDetails;
        return Task.FromResult(new byte[] { 1 });
    }
}
