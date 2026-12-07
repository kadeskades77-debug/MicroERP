using MicroERP.Application.Features.Payrolls.DTOs;
using MicroERP.Application.Features.Payrolls.Interfaces;
using MicroERP.Application.Features.Payrolls.Reports.Queries;
using MicroERP.Domin.Enums;
using QuestPDF.Infrastructure;
using Xunit;

namespace MicroERP.SelfServiceTests;

public sealed class MyPayslipPdfServiceTests
{
    public MyPayslipPdfServiceTests()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    private sealed class FakePayrollQueries : IPayrollQueries
    {
        public int? ReceivedEmployeeId { get; private set; }

        public int? ReceivedPayrollId { get; private set; }

        public MyPayslipDto? Payslip { get; set; }

        public Task<MyPayslipDto?> GetMyPayslipAsync(
            int employeeId,
            int payrollId,
            CancellationToken cancellationToken)
        {
            ReceivedEmployeeId = employeeId;
            ReceivedPayrollId = payrollId;

            return Task.FromResult(Payslip);
        }

        public Task<List<MyPayslipListItemDto>> GetMyPayslipsAsync(
            int employeeId,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<MicroERP.Application.Common.Models.Result<MicroERP.Application.Common.Models.PagedResult<PayrollListDto>>> GetPagedAsync(
            MicroERP.Application.Features.Payrolls.DTOs.PayrollFilterDto filter,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<MicroERP.Application.Common.Models.Result<List<PayrollListDto>>> GetAllAsync(
            MicroERP.Application.Features.Payrolls.DTOs.PayrollFilterDto filter,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<MicroERP.Application.Common.Models.Result<List<PayrollPeriodDto>>> GetPeriodsAsync(
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<MicroERP.Application.Common.Models.Result<PayrollPeriodDto?>> GetPeriodByIdAsync(
            int id,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<MicroERP.Application.Common.Models.Result<List<PayrollListDto>>> GetByPeriodAsync(
            int periodId,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<MicroERP.Application.Common.Models.Result<PayrollDetailsDto>> GetDetailsAsync(
            int payrollId,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<MicroERP.Application.Common.Models.Result<List<PayrollListDto>>> GetByEmployeeAsync(
            int employeeId,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<MicroERP.Application.Common.Models.Result<List<PayrollListDto>>> GetPaidPayrollsAsync(
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<MicroERP.Application.Common.Models.Result<PayslipDto>> GetPayslipAsync(
            int payrollId,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<MicroERP.Application.Common.Models.Result<PayrollValidationResultDto>> ValidatePeriodAsync(
            int periodId,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private static MyPayslipDto CreateMaskedPayslip() => new()
    {
        PayrollId = 7,
        EmployeeName = "Employee A",
        Department = "Engineering",
        Year = 2026,
        Month = 2,
        StartDate = new DateOnly(2026, 2, 1),
        EndDate = new DateOnly(2026, 2, 28),
        GrossSalary = 10000m,
        TotalAllowances = 500m,
        TotalOvertime = 200m,
        TotalDeductions = 700m,
        NetSalary = 8000m,
        Status = PayrollStatus.Paid,
        PaidOn = new DateTime(2026, 3, 1),
        BankName = "Test Bank",
        BankAccountNumber = "************3456",
        IBAN = "***********************7890",
        Items =
        [
            new MicroERP.Application.Features.Payrolls.Reports.DTOs.EmployeePayslipItemDto
            {
                Id = 1,
                ItemName = "Basic Salary",
                Type = SalaryComponentType.Basic,
                Amount = 9300m,
                Source = PayrollItemSource.SalaryComponent,
            },
        ],
    };

    [Fact]
    public async Task GenerateAsync_DelegatesOwnershipToScopedQuery()
    {
        var query = new FakePayrollQueries { Payslip = CreateMaskedPayslip() };
        var service = new MyPayslipPdfService(query);

        await service.GenerateAsync(42, 7, CancellationToken.None);

        Assert.Equal(42, query.ReceivedEmployeeId);
        Assert.Equal(7, query.ReceivedPayrollId);
    }

    [Fact]
    public async Task GenerateAsync_OwnPaidPayslip_ReturnsPdfBytes()
    {
        var query = new FakePayrollQueries { Payslip = CreateMaskedPayslip() };
        var service = new MyPayslipPdfService(query);

        var bytes = await service.GenerateAsync(
            42,
            7,
            CancellationToken.None);

        Assert.NotNull(bytes);
        Assert.NotEmpty(bytes);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
    }

    [Fact]
    public async Task GenerateAsync_PayslipNotFound_ReturnsNull()
    {
        var query = new FakePayrollQueries { Payslip = null };
        var service = new MyPayslipPdfService(query);

        var bytes = await service.GenerateAsync(
            42,
            999,
            CancellationToken.None);

        Assert.Null(bytes);
    }
}
