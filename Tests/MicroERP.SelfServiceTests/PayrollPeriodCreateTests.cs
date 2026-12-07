using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Payrolls.DTOs;
using MicroERP.Application.Features.Payrolls.Services;
using MicroERP.Application.Features.Payrolls.Validators;
using MicroERP.Domin.Enums;
using MicroERP.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MicroERP.SelfServiceTests;

public sealed class PayrollPeriodCreateTests : IDisposable
{
    private readonly ApplicationDbContext _context;
    private readonly PayrollService _service;

    public PayrollPeriodCreateTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"selfservice-periodcreate-{Guid.NewGuid()}")
            .Options;

        _context = new ApplicationDbContext(options);

        _service = new PayrollService(
            _context,
            null!,
            null!,
            null!,
            new CapturingAuditService(),
            null!);
    }

    public void Dispose()
    {
        _context.Dispose();
    }


    // =========================================================
    // Both dates omitted -> full selected month
    // =========================================================

    [Fact]
    public async Task Create_PeriodWithoutDates_October2026_UsesFullMonth()
    {
        var result = await _service.CreatePeriodAsync(
            new CreatePayrollPeriodDto { Year = 2026, Month = 10 },
            CancellationToken.None);

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Equal(new DateOnly(2026, 10, 1), result.Data!.StartDate);
        Assert.Equal(new DateOnly(2026, 10, 31), result.Data.EndDate);
    }

    [Fact]
    public async Task Create_PeriodWithoutDates_FebruaryLeapYear_UsesFullMonth()
    {
        var result = await _service.CreatePeriodAsync(
            new CreatePayrollPeriodDto { Year = 2028, Month = 2 },
            CancellationToken.None);

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Equal(new DateOnly(2028, 2, 1), result.Data!.StartDate);
        Assert.Equal(new DateOnly(2028, 2, 29), result.Data.EndDate);
    }

    [Fact]
    public async Task Create_PeriodWithoutDates_FebruaryNonLeapYear_UsesFullMonth()
    {
        var result = await _service.CreatePeriodAsync(
            new CreatePayrollPeriodDto { Year = 2027, Month = 2 },
            CancellationToken.None);

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Equal(new DateOnly(2027, 2, 1), result.Data!.StartDate);
        Assert.Equal(new DateOnly(2027, 2, 28), result.Data.EndDate);
    }


    // =========================================================
    // Both dates supplied -> exact values preserved
    // =========================================================

    [Fact]
    public async Task Create_PeriodWithBothDates_PreservesExactValues()
    {
        var result = await _service.CreatePeriodAsync(
            new CreatePayrollPeriodDto
            {
                Year = 2026,
                Month = 10,
                StartDate = new DateOnly(2026, 10, 5),
                EndDate = new DateOnly(2026, 10, 20),
            },
            CancellationToken.None);

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Equal(new DateOnly(2026, 10, 5), result.Data!.StartDate);
        Assert.Equal(new DateOnly(2026, 10, 20), result.Data.EndDate);
    }


    // =========================================================
    // Only one date supplied -> rejected
    // =========================================================

    [Fact]
    public async Task Create_PeriodWithOnlyStartDate_Rejected()
    {
        var result = await _service.CreatePeriodAsync(
            new CreatePayrollPeriodDto
            {
                Year = 2026,
                Month = 10,
                StartDate = new DateOnly(2026, 10, 1),
            },
            CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains(
            "both be provided or both be omitted",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Create_PeriodWithOnlyEndDate_Rejected()
    {
        var result = await _service.CreatePeriodAsync(
            new CreatePayrollPeriodDto
            {
                Year = 2026,
                Month = 10,
                EndDate = new DateOnly(2026, 10, 31),
            },
            CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains(
            "both be provided or both be omitted",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
    }


    // =========================================================
    // StartDate later than EndDate -> rejected
    // =========================================================

    [Fact]
    public async Task Create_PeriodWithStartDateAfterEndDate_Rejected()
    {
        var result = await _service.CreatePeriodAsync(
            new CreatePayrollPeriodDto
            {
                Year = 2026,
                Month = 10,
                StartDate = new DateOnly(2026, 10, 20),
                EndDate = new DateOnly(2026, 10, 5),
            },
            CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains(
            "on or before EndDate",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
    }


    // =========================================================
    // Persisted period always has valid non-null dates
    // =========================================================

    [Fact]
    public async Task Create_PeriodWithoutDates_PersistsNonNullDates()
    {
        var result = await _service.CreatePeriodAsync(
            new CreatePayrollPeriodDto { Year = 2026, Month = 11 },
            CancellationToken.None);

        Assert.True(result.Success);

        var persisted = await _context.PayrollPeriods
            .SingleAsync(x => x.Year == 2026 && x.Month == 11);

        Assert.Equal(new DateOnly(2026, 11, 1), persisted.StartDate);
        Assert.Equal(new DateOnly(2026, 11, 30), persisted.EndDate);
        Assert.Equal(PayrollPeriodStatus.Open, persisted.Status);
    }


    // =========================================================
    // Existing validations preserved
    // =========================================================

    [Fact]
    public async Task Create_DuplicateYearMonth_Rejected()
    {
        await _service.CreatePeriodAsync(
            new CreatePayrollPeriodDto { Year = 2026, Month = 10 },
            CancellationToken.None);

        var result = await _service.CreatePeriodAsync(
            new CreatePayrollPeriodDto
            {
                Year = 2026,
                Month = 10,
                StartDate = new DateOnly(2026, 10, 2),
                EndDate = new DateOnly(2026, 10, 28),
            },
            CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains(
            "already exists",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
    }


    // =========================================================
    // Validator rules (unit)
    // =========================================================

    [Fact]
    public async Task Validator_BothDatesOmitted_IsValid()
    {
        var validator = new CreatePayrollPeriodValidator();

        var result = await validator.ValidateAsync(
            new CreatePayrollPeriodDto { Year = 2026, Month = 10 });

        Assert.True(result.IsValid);
    }

    [Fact]
    public async Task Validator_BothDatesSupplied_IsValid()
    {
        var validator = new CreatePayrollPeriodValidator();

        var result = await validator.ValidateAsync(
            new CreatePayrollPeriodDto
            {
                Year = 2026,
                Month = 10,
                StartDate = new DateOnly(2026, 10, 1),
                EndDate = new DateOnly(2026, 10, 31),
            });

        Assert.True(result.IsValid);
    }

    [Fact]
    public async Task Validator_OnlyStartDate_Rejected()
    {
        var validator = new CreatePayrollPeriodValidator();

        var result = await validator.ValidateAsync(
            new CreatePayrollPeriodDto
            {
                Year = 2026,
                Month = 10,
                StartDate = new DateOnly(2026, 10, 1),
            });

        Assert.False(result.IsValid);
        Assert.Contains(
            result.Errors,
            x => x.ErrorMessage ==
                "StartDate and EndDate must both be provided or both be omitted.");
    }

    [Fact]
    public async Task Validator_OnlyEndDate_Rejected()
    {
        var validator = new CreatePayrollPeriodValidator();

        var result = await validator.ValidateAsync(
            new CreatePayrollPeriodDto
            {
                Year = 2026,
                Month = 10,
                EndDate = new DateOnly(2026, 10, 31),
            });

        Assert.False(result.IsValid);
        Assert.Contains(
            result.Errors,
            x => x.ErrorMessage ==
                "StartDate and EndDate must both be provided or both be omitted.");
    }

    [Fact]
    public async Task Validator_StartDateAfterEndDate_Rejected()
    {
        var validator = new CreatePayrollPeriodValidator();

        var result = await validator.ValidateAsync(
            new CreatePayrollPeriodDto
            {
                Year = 2026,
                Month = 10,
                StartDate = new DateOnly(2026, 10, 20),
                EndDate = new DateOnly(2026, 10, 5),
            });

        Assert.False(result.IsValid);
        Assert.Contains(
            result.Errors,
            x => x.ErrorMessage ==
                "StartDate must be on or before EndDate.");
    }

    [Fact]
    public async Task Validator_InvalidMonth_Rejected()
    {
        var validator = new CreatePayrollPeriodValidator();

        var result = await validator.ValidateAsync(
            new CreatePayrollPeriodDto { Year = 2026, Month = 13 });

        Assert.False(result.IsValid);
    }

    [Fact]
    public async Task Validator_InvalidYear_Rejected()
    {
        var validator = new CreatePayrollPeriodValidator();

        var result = await validator.ValidateAsync(
            new CreatePayrollPeriodDto { Year = 1999, Month = 10 });

        Assert.False(result.IsValid);
    }
}
