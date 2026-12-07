using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using AutoMapper;
using MicroERP.Application.Features.Payrolls.Reports.DTOs;
using MicroERP.Application.Features.Payrolls.Reports.Mappers;
using MicroERP.Application.Features.Payrolls.Reports.Queries;
using MicroERP.Application.Features.Payrolls.Reports.Validators;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Entities.Payrolls;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;
using MicroERP.Persistence;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Infrastructure;
using Xunit;
using Xunit.Abstractions;

namespace MicroERP.SelfServiceTests;

public sealed class PayrollBulkPayslipPdfServiceTests : IDisposable
{
    private readonly ApplicationDbContext _context;
    private readonly PayrollReportQueries _queries;
    private readonly PayrollBulkPayslipPdfService _service;
    private readonly ITestOutputHelper _output;

    public PayrollBulkPayslipPdfServiceTests(ITestOutputHelper output)
    {
        QuestPDF.Settings.License = LicenseType.Community;

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"bulk-payslip-{Guid.NewGuid()}")
            .Options;

        _context = new ApplicationDbContext(options);
        _output = output;

        IMapper mapper = new MapperConfiguration(
                cfg => cfg.AddProfile<PayrollReportProfile>())
            .CreateMapper();

        _queries = new PayrollReportQueries(_context, mapper);
        _service = new PayrollBulkPayslipPdfService(
            _queries,
            new BulkPayslipExportDtoValidator());
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private Employee AddEmployee(string userId, string fullName)
    {
        var department = new Department
        {
            Code = "ENG",
            NameAr = "Engineering",
            NameEn = "Engineering",
        };

        var user = new ApplicationUser
        {
            Id = userId,
            UserName = fullName,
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

    private PayrollPeriod AddPeriod(int year, int month)
    {
        var period = new PayrollPeriod
        {
            Year = year,
            Month = month,
            Status = PayrollPeriodStatus.Open,
            StartDate = new DateOnly(year, month, 1),
            EndDate = new DateOnly(year, month, 28),
        };

        _context.PayrollPeriods.Add(period);
        _context.SaveChanges();

        return period;
    }

    private Payroll AddPayroll(
        Employee employee,
        PayrollPeriod period,
        PayrollStatus status,
        bool withItems = false)
    {
        var payroll = new Payroll
        {
            Employee = employee,
            PayrollPeriod = period,
            GrossSalary = 10000m,
            NetSalary = 8000m,
            Status = status,
            PaidOn = status == PayrollStatus.Paid
                ? new DateTime(2026, 2, 1)
                : null,
            BankName = "Test Bank",
        };

        _context.Payrolls.Add(payroll);
        _context.SaveChanges();

        if (withItems)
        {
            _context.AddRange(
                new PayrollItem
                {
                    Payroll = payroll,
                    ItemName = "Basic Salary",
                    Type = SalaryComponentType.Basic,
                    Amount = 8000m,
                    Source = PayrollItemSource.SalaryComponent,
                },
                new PayrollItem
                {
                    Payroll = payroll,
                    ItemName = "Overtime",
                    Type = SalaryComponentType.Allowance,
                    Amount = 2000m,
                    Source = PayrollItemSource.Overtime,
                });

            _context.SaveChanges();
        }

        return payroll;
    }

    [Fact]
    public async Task GenerateAsync_MixedPaidAndApproved_ExportsPaidOnlyAndSkipsOthers()
    {
        var period = AddPeriod(2026, 3);
        var paidA = AddPayroll(AddEmployee("u1", "Employee A"), period, PayrollStatus.Paid);
        var approved = AddPayroll(AddEmployee("u2", "Employee B"), period, PayrollStatus.Approved);
        var paidB = AddPayroll(AddEmployee("u3", "Employee C"), period, PayrollStatus.Paid);

        var result = await _service.GenerateAsync(new BulkPayslipExportDto
        {
            Ids = new List<int> { paidA.Id, approved.Id, paidB.Id },
        });

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);
        Assert.Equal(3, result.Data!.Requested);
        Assert.Equal(2, result.Data.Exported);
        Assert.Equal(new List<int> { approved.Id }, result.Data.SkippedIds);
        Assert.StartsWith(
            "%PDF",
            Encoding.ASCII.GetString(result.Data.Pdf, 0, 5));
    }

    [Fact]
    public async Task GenerateAsync_UnknownIds_AreSkipped()
    {
        var period = AddPeriod(2026, 3);
        var paid = AddPayroll(AddEmployee("u1", "Employee A"), period, PayrollStatus.Paid);
        const int missingId = 987654321;

        var result = await _service.GenerateAsync(new BulkPayslipExportDto
        {
            Ids = new List<int> { paid.Id, missingId },
        });

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);
        Assert.Equal(1, result.Data!.Exported);
        Assert.Equal(new List<int> { missingId }, result.Data.SkippedIds);
    }

    [Fact]
    public async Task GenerateAsync_DuplicateIds_ReturnsValidationFailure()
    {
        var period = AddPeriod(2026, 3);
        var paid = AddPayroll(AddEmployee("u1", "Employee A"), period, PayrollStatus.Paid);

        var result = await _service.GenerateAsync(new BulkPayslipExportDto
        {
            Ids = new List<int> { paid.Id, paid.Id },
        });

        Assert.False(result.Success);
        Assert.Null(result.Data);
        Assert.Contains("Duplicate", result.Message);
    }

    [Fact]
    public async Task GenerateAsync_AllRequestedIdsSkipped_ReturnsFailureWithoutPdf()
    {
        var period = AddPeriod(2026, 3);
        var approved = AddPayroll(AddEmployee("u1", "Employee A"), period, PayrollStatus.Approved);
        const int missingId = 987654321;

        var result = await _service.GenerateAsync(new BulkPayslipExportDto
        {
            Ids = new List<int> { approved.Id, missingId },
        });

        Assert.False(result.Success);
        Assert.Null(result.Data);
        Assert.Contains("skipped", result.Message);
    }

    [Fact]
    public async Task GenerateAsync_EmptyIdList_ReturnsValidationFailure()
    {
        var result = await _service.GenerateAsync(new BulkPayslipExportDto
        {
            Ids = new List<int>(),
        });

        Assert.False(result.Success);
        Assert.Null(result.Data);
        Assert.Equal("At least one payslip must be selected.", result.Message);
    }

    [Fact]
    public async Task GenerateAsync_NullIdList_ReturnsValidationFailure()
    {
        var result = await _service.GenerateAsync(new BulkPayslipExportDto
        {
            Ids = null!,
        });

        Assert.False(result.Success);
        Assert.Null(result.Data);
        Assert.Equal("At least one payslip must be selected.", result.Message);
    }

    [Fact]
    public async Task GenerateAsync_NonPositiveId_ReturnsValidationFailure()
    {
        var result = await _service.GenerateAsync(new BulkPayslipExportDto
        {
            Ids = new List<int> { 0 },
        });

        Assert.False(result.Success);
        Assert.Contains("greater than zero", result.Message);
    }

    [Fact]
    public async Task GenerateAsync_MoreThanMaxIds_ReturnsValidationFailure()
    {
        var result = await _service.GenerateAsync(new BulkPayslipExportDto
        {
            Ids = Enumerable
                .Range(1, BulkPayslipExportDto.MaxIds + 1)
                .ToList(),
        });

        Assert.False(result.Success);
        Assert.Contains(
            $"maximum of {BulkPayslipExportDto.MaxIds}",
            result.Message);
    }

    [Fact]
    public void Validator_DuplicateIds_AreRejected()
    {
        var validator = new BulkPayslipExportDtoValidator();

        var validation = validator.Validate(new BulkPayslipExportDto
        {
            Ids = new List<int> { 5, 5 },
        });

        Assert.False(validation.IsValid);
        Assert.Contains(
            validation.Errors,
            x => x.ErrorMessage.Contains("Duplicate"));
    }

    [Fact]
    public async Task GenerateAsync_MultiplePaidPayslips_ProducesOnePagePerPayslipInSingleDocument()
    {
        var period = AddPeriod(2026, 3);
        var ids = new List<int>();
        for (var i = 0; i < 3; i++)
        {
            var payroll = AddPayroll(
                AddEmployee($"u{i}", $"Employee {i}"),
                period,
                PayrollStatus.Paid,
                withItems: true);
            ids.Add(payroll.Id);
        }

        var result = await _service.GenerateAsync(new BulkPayslipExportDto
        {
            Ids = ids,
        });

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);
        Assert.Equal(3, result.Data!.Exported);

        var text = Encoding.Latin1.GetString(result.Data.Pdf);
        Assert.StartsWith("%PDF", text);

        var pageCount = Regex.Matches(text, @"/Type\s*/Page(?!s)").Count;
        Assert.Equal(3, pageCount);
    }

    [Fact]
    public async Task R6Benchmark_BatchSizes_GenerateWithinThreshold_AndConfiguredCapAchievable()
    {
        var sizes = new[] { 10, 25, 50 };
        var period = AddPeriod(2026, 4);
        var paidIds = new List<int>();

        for (var i = 0; i < sizes.Max(); i++)
        {
            var payroll = AddPayroll(
                AddEmployee($"bench-user-{i}", $"Bench Employee {i}"),
                period,
                PayrollStatus.Paid,
                withItems: true);
            paidIds.Add(payroll.Id);
        }

        foreach (var size in sizes)
        {
            var stopwatch = Stopwatch.StartNew();
            var result = await _service.GenerateAsync(new BulkPayslipExportDto
            {
                Ids = paidIds.Take(size).ToList(),
            });
            stopwatch.Stop();

            _output.WriteLine(
                $"bulk payslip export size={size} elapsedMs={stopwatch.ElapsedMilliseconds}");

            Assert.True(result.Success, result.Message);
            Assert.Equal(size, result.Data!.Exported);
            Assert.True(
                stopwatch.ElapsedMilliseconds < 30_000,
                $"size {size} took {stopwatch.ElapsedMilliseconds} ms");
        }

        Assert.True(
            BulkPayslipExportDto.MaxIds <= sizes.Max(),
            "the configured cap must be covered by the benchmarked sizes");

        var capResult = await _service.GenerateAsync(new BulkPayslipExportDto
        {
            Ids = paidIds.Take(BulkPayslipExportDto.MaxIds).ToList(),
        });

        Assert.True(capResult.Success, capResult.Message);
        Assert.Equal(
            BulkPayslipExportDto.MaxIds,
            capResult.Data!.Exported);
    }
}
