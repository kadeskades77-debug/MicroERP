using Micro_ERP.Controllers.EmployeeControllers;
using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Employees.Interfaces;
using MicroERP.Application.Features.Payrolls.DTOs;
using MicroERP.Application.Features.Payrolls.Interfaces;
using MicroERP.Application.Features.Payrolls.Reports.Interfaces;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.Reflection;
using System.Security.Claims;
using Xunit;

namespace MicroERP.SelfServiceTests;

public sealed class MyPayslipControllerTests
{
    private sealed class FakeEmployeeQueries : IEmployeeQueries
    {
        public Employee? Employee { get; set; }

        public Task<Employee?> GetByUserIdAsync(string userId)
            => Task.FromResult(Employee);

        public Task<Employee?> GetByIdAsync(int id)
            => throw new NotSupportedException();

        public Task<Employee?> GetByIdWithDepartmentAsync(int id)
            => throw new NotSupportedException();

        public Task<Employee?> GetByIdWithUserAsync(int id)
            => throw new NotSupportedException();

        public Task<Employee?> GetByIdWithUserAndDepartmentAsync(int id)
            => throw new NotSupportedException();

        public Task<bool> ExistsAsync(int id)
            => throw new NotSupportedException();

        public Task<bool> PhoneExistsAsync(string phone)
            => throw new NotSupportedException();

        public Task<bool> PhoneExistsAsync(string phone, int excludeEmployeeId)
            => throw new NotSupportedException();

        public Task<List<MicroERP.Application.Features.Employees.DTOs.EmployeeListDto>> GetAllAsync(
            MicroERP.Application.Features.Employees.DTOs.EmployeeFilterDto? filter = null)
            => throw new NotSupportedException();

        public Task<List<MicroERP.Application.Features.Employees.DTOs.EmployeeListDto>> GetDeletedAsync()
            => throw new NotSupportedException();

        public Task<Employee?> GetDeletedByIdAsync(int id)
            => throw new NotSupportedException();
    }

    private sealed class FakePayrollQueries : IPayrollQueries
    {
        private readonly List<(int PayrollId, int OwnerEmployeeId, PayrollStatus Status)> _payrolls = [];

        public int? ReceivedEmployeeId { get; private set; }

        public int? ReceivedListEmployeeId { get; private set; }

        public void SeedPayroll(
            int payrollId,
            int ownerEmployeeId,
            PayrollStatus status)
        {
            _payrolls.Add((payrollId, ownerEmployeeId, status));
        }

        public Task<MyPayslipDto?> GetMyPayslipAsync(
            int employeeId,
            int payrollId,
            CancellationToken cancellationToken)
        {
            ReceivedEmployeeId = employeeId;

            var match = _payrolls.FirstOrDefault(p =>
                p.PayrollId == payrollId &&
                p.OwnerEmployeeId == employeeId &&
                p.Status == PayrollStatus.Paid);

            MyPayslipDto? dto = match == default
                ? null
                : new MyPayslipDto
                {
                    PayrollId = match.PayrollId,
                    EmployeeName = "Employee A",
                    Department = "Engineering",
                    Year = 2026,
                    Month = 2,
                    Status = PayrollStatus.Paid,
                };

            return Task.FromResult(dto);
        }

        public Task<List<MyPayslipListItemDto>> GetMyPayslipsAsync(
            int employeeId,
            CancellationToken cancellationToken)
        {
            ReceivedListEmployeeId = employeeId;

            var items = _payrolls
                .Where(p => p.OwnerEmployeeId == employeeId &&
                            p.Status == PayrollStatus.Paid)
                .Select(p => new MyPayslipListItemDto
                {
                    PayrollId = p.PayrollId,
                    Year = 2026,
                    Month = 2,
                    Status = p.Status,
                })
                .ToList();

            return Task.FromResult(items);
        }

        public Task<MicroERP.Application.Common.Models.Result<PagedResult<PayrollListDto>>> GetPagedAsync(
            PayrollFilterDto filter,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<MicroERP.Application.Common.Models.Result<List<PayrollListDto>>> GetAllAsync(
            PayrollFilterDto filter,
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

    private sealed class FakeMyPayslipPdfService : IMyPayslipPdfService
    {
        public int? ReceivedEmployeeId { get; private set; }

        public int? ReceivedPayrollId { get; private set; }

        public byte[]? FileBytes { get; set; } =
            "%PDF"u8.ToArray();

        public Task<byte[]?> GenerateAsync(
            int employeeId,
            int payrollId,
            CancellationToken cancellationToken = default)
        {
            ReceivedEmployeeId = employeeId;
            ReceivedPayrollId = payrollId;

            return Task.FromResult(FileBytes);
        }
    }

    private static MyEmployeeController CreateController(
        FakeEmployeeQueries employeeQueries,
        FakePayrollQueries payrollQueries,
        FakeMyPayslipPdfService pdfService,
        string? userId = "user-a")
    {
        var controller = new MyEmployeeController(
            null!,
            null!,
            employeeQueries,
            null!,
            null!,
            null!,
            null!,
            payrollQueries,
            pdfService,
            null!);

        var identity = userId is null
            ? new ClaimsIdentity()
            : new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, userId)],
                "TestAuth");

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(identity),
            },
        };

        return controller;
    }

    private static FakeEmployeeQueries EmployeeA()
        => new()
        {
            Employee = new Employee
            {
                Id = 42,
                UserId = "user-a",
                User = new MicroERP.Domin.Identity.ApplicationUser
                {
                    Id = "user-a",
                    FullName = "Employee A",
                    UserName = "user-a",
                },
            },
        };

    private static string NotFoundMessage(IActionResult result)
    {
        var notFound = Assert.IsType<NotFoundObjectResult>(result);
        return notFound.Value?.ToString() ?? string.Empty;
    }

    [Fact]
    public async Task GetMyPayslip_UsesAuthenticatedUsersEmployeeId()
    {
        var employeeQueries = EmployeeA();
        var payrollQueries = new FakePayrollQueries();
        payrollQueries.SeedPayroll(10, 42, PayrollStatus.Paid);

        var controller = CreateController(
            employeeQueries,
            payrollQueries,
            new FakeMyPayslipPdfService());

        await controller.GetMyPayslip(10, CancellationToken.None);

        Assert.Equal(42, payrollQueries.ReceivedEmployeeId);
    }

    [Fact]
    public async Task GetMyPayslip_NonexistentPayslip_Returns404()
    {
        var controller = CreateController(
            EmployeeA(),
            new FakePayrollQueries(),
            new FakeMyPayslipPdfService());

        var result = await controller.GetMyPayslip(
            999999,
            CancellationToken.None);

        Assert.Equal("Payslip not found.", NotFoundMessage(result));
    }

    [Fact]
    public async Task GetMyPayslip_AnotherEmployeesPayslip_IsIndistinguishableFromNonexistent()
    {
        var payrollQueries = new FakePayrollQueries();
        payrollQueries.SeedPayroll(10, ownerEmployeeId: 99, PayrollStatus.Paid);

        var controller = CreateController(
            EmployeeA(),
            payrollQueries,
            new FakeMyPayslipPdfService());

        var crossEmployeeResult = await controller.GetMyPayslip(
            10,
            CancellationToken.None);
        var crossEmployeeMessage = NotFoundMessage(crossEmployeeResult);

        var controller2 = CreateController(
            EmployeeA(),
            payrollQueries,
            new FakeMyPayslipPdfService());
        var nonexistentResult = await controller2.GetMyPayslip(
            888888,
            CancellationToken.None);
        var nonexistentMessage = NotFoundMessage(nonexistentResult);

        Assert.Equal(nonexistentMessage, crossEmployeeMessage);
        Assert.Equal("Payslip not found.", crossEmployeeMessage);
    }

    [Fact]
    public async Task GetMyPayslip_MissingEmployeeProfile_ReturnsProfileNotFound()
    {
        var employeeQueries = new FakeEmployeeQueries { Employee = null };

        var controller = CreateController(
            employeeQueries,
            new FakePayrollQueries(),
            new FakeMyPayslipPdfService());

        var result = await controller.GetMyPayslip(
            10,
            CancellationToken.None);

        Assert.Equal("Employee profile not found.", NotFoundMessage(result));
    }

    [Fact]
    public async Task GetMyPayslip_NoAuthenticatedIdentity_ThrowsUnauthorized()
    {
        var controller = CreateController(
            EmployeeA(),
            new FakePayrollQueries(),
            new FakeMyPayslipPdfService(),
            userId: null);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => controller.GetMyPayslip(10, CancellationToken.None));
    }

    [Fact]
    public async Task DownloadPdf_OwnPaidPayslip_ReturnsPdfFileResult()
    {
        var employeeQueries = EmployeeA();
        var pdfService = new FakeMyPayslipPdfService
        {
            FileBytes = "%PDF-1.4 test"u8.ToArray(),
        };

        var controller = CreateController(
            employeeQueries,
            new FakePayrollQueries(),
            pdfService);

        var result = await controller.DownloadMyPayslipPdf(
            10,
            CancellationToken.None);

        var file = Assert.IsType<FileContentResult>(result);
        Assert.Equal("application/pdf", file.ContentType);
        Assert.Equal(42, pdfService.ReceivedEmployeeId);
        Assert.Equal(10, pdfService.ReceivedPayrollId);
        Assert.Contains("Payslip-", file.FileDownloadName);
    }

    [Fact]
    public async Task DownloadPdf_PayslipNotFound_ReturnsSame404AsJson()
    {
        var pdfService = new FakeMyPayslipPdfService { FileBytes = null };

        var controller = CreateController(
            EmployeeA(),
            new FakePayrollQueries(),
            pdfService);

        var pdfResult = await controller.DownloadMyPayslipPdf(
            777,
            CancellationToken.None);

        var jsonController = CreateController(
            EmployeeA(),
            new FakePayrollQueries(),
            new FakeMyPayslipPdfService());
        var jsonResult = await jsonController.GetMyPayslip(
            777,
            CancellationToken.None);

        Assert.Equal(
            NotFoundMessage(jsonResult),
            NotFoundMessage(pdfResult));
    }

    [Fact]
    public async Task GetMyPayslips_ReturnsOnlyAuthenticatedUsersList()
    {
        var payrollQueries = new FakePayrollQueries();
        payrollQueries.SeedPayroll(1, 42, PayrollStatus.Paid);
        payrollQueries.SeedPayroll(2, 99, PayrollStatus.Paid);
        payrollQueries.SeedPayroll(3, 42, PayrollStatus.Draft);

        var controller = CreateController(
            EmployeeA(),
            payrollQueries,
            new FakeMyPayslipPdfService());

        var result = await controller.GetMyPayslips(
            CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result);
        var items = Assert.IsType<List<MyPayslipListItemDto>>(ok.Value);

        Assert.Equal(42, payrollQueries.ReceivedListEmployeeId);
        Assert.Single(items);
        Assert.Equal(1, items[0].PayrollId);
    }

    [Fact]
    public void SelfServicePayslipsActions_AllRequireMyPayslipPolicy()
    {
        var actions = new[]
        {
            nameof(MyEmployeeController.GetMyPayslips),
            nameof(MyEmployeeController.GetMyPayslip),
            nameof(MyEmployeeController.DownloadMyPayslipPdf),
        };

        foreach (var actionName in actions)
        {
            var method = typeof(MyEmployeeController).GetMethod(actionName);
            Assert.NotNull(method);

            var authorize = method!
                .GetCustomAttributes<AuthorizeAttribute>()
                .FirstOrDefault();

            Assert.NotNull(authorize);
            Assert.Equal(EmployeePermissions.Payslip.My, authorize!.Policy);
        }
    }

    [Fact]
    public void MyEmployeeController_RequiresAuthentication()
    {
        var authorize = typeof(MyEmployeeController)
            .GetCustomAttributes<AuthorizeAttribute>()
            .FirstOrDefault();

        Assert.NotNull(authorize);
        Assert.Null(authorize!.Policy);
    }
}
