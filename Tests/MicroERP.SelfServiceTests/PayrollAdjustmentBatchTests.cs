using AutoMapper;
using MicroERP.Application.Common.Mappings;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Payrolls.Adjustments.DTOs;
using MicroERP.Application.Features.Payrolls.Adjustments.Services;
using MicroERP.Application.Features.Payrolls.Adjustments.Validators;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Entities.Payrolls;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;
using MicroERP.Persistence;
using Micro_ERP.Controllers.Payroll;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace MicroERP.SelfServiceTests;

public sealed class PayrollAdjustmentBatchTests : IDisposable
{
    private readonly ApplicationDbContext _context;
    private readonly IMapper _mapper;
    private readonly PayrollAdjustmentService _service;
    private readonly PayrollAdjustmentsController _controller;

    public PayrollAdjustmentBatchTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"selfservice-adjbatch-{Guid.NewGuid()}")
            // CreateBatchAsync opens a transaction; InMemory ignores it
            // (same pattern as PayrollAdjustmentOvertimeLinkTests).
            .ConfigureWarnings(x =>
                x.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        _context = new ApplicationDbContext(options);

        _mapper = new MapperConfiguration(
                cfg => cfg.AddProfile<PayrollAdjustmentProfile>())
            .CreateMapper();

        _service = new PayrollAdjustmentService(
            _context,
            _mapper,
            new CapturingAuditService(),
            new CreatePayrollAdjustmentForAllEmployeesValidator());

        _controller = new PayrollAdjustmentsController(
            _service,
            null!);
    }

    public void Dispose()
    {
        _context.Dispose();
    }


    // =========================================================
    // Helpers
    // =========================================================

    private Employee AddEmployee(
        string userId,
        string fullName,
        EmployeeStatus status = EmployeeStatus.Active,
        bool isActive = true,
        bool isDeleted = false)
    {
        var department = new Department
        {
            Code = "DEPT-" + userId,
            NameAr = "Department",
            NameEn = "Department",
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
            Status = status,
            IsActive = isActive,
            IsDeleted = isDeleted,
        };

        _context.Employees.Add(employee);
        _context.SaveChanges();

        // Audit rules force IsActive = true / IsDeleted = false on insert,
        // so apply the intended flags after the row exists.
        if (!isActive || isDeleted)
        {
            employee.IsActive = isActive;
            employee.IsDeleted = isDeleted;
            _context.SaveChanges();
        }

        return employee;
    }

    private PayrollPeriod AddPeriod(
        int year = 2026,
        int month = 10,
        PayrollPeriodStatus status = PayrollPeriodStatus.Open)
    {
        var period = new PayrollPeriod
        {
            Year = year,
            Month = month,
            Status = status,
            StartDate = new DateOnly(year, month, 1),
            EndDate = new DateOnly(year, month, 28),
        };

        _context.PayrollPeriods.Add(period);
        _context.SaveChanges();

        return period;
    }

    private SalaryComponent AddSalaryComponent()
    {
        var component = new SalaryComponent
        {
            NameAr = "Bonus",
            NameEn = "Bonus",
            Code = "BON",
        };

        _context.SalaryComponents.Add(component);
        _context.SaveChanges();

        return component;
    }

    private void SeedAdjustment(
        int employeeId,
        int periodId,
        string title,
        AdjustmentType type,
        bool isApplied = false)
    {
        _context.PayrollAdjustments.Add(new PayrollAdjustment
        {
            EmployeeId = employeeId,
            PayrollPeriodId = periodId,
            SalaryComponentId = null,
            Type = type,
            Title = title,
            Notes = null,
            Amount = 100m,
            IsApplied = isApplied,
        });

        _context.SaveChanges();
    }

    private static CreatePayrollAdjustmentForAllEmployeesDto MakeDto(
        int periodId,
        PayrollAdjustmentTargetingMode mode,
        List<int>? employeeIds = null,
        int? salaryComponentId = null)
    {
        return new CreatePayrollAdjustmentForAllEmployeesDto
        {
            PayrollPeriodId = periodId,
            SalaryComponentId = salaryComponentId,
            Type = AdjustmentType.Bonus,
            Title = "Batch Bonus",
            Notes = null,
            Amount = 500m,
            TargetingMode = mode,
            EmployeeIds = employeeIds,
        };
    }

    private int AdjustmentCount()
    {
        return _context.PayrollAdjustments.Count();
    }


    // =========================================================
    // Targeting modes
    // =========================================================

    [Fact]
    public async Task AllMode_CreatesForActiveAndOnLeave_ExcludesInactive()
    {
        var active = AddEmployee("u1", "Active User");
        var onLeave = AddEmployee(
            "u2", "On Leave User",
            EmployeeStatus.OnLeave, isActive: true);
        AddEmployee(
            "u3", "Resigned User",
            EmployeeStatus.Resigned, isActive: false);

        var period = AddPeriod();

        var result = await _service.CreateBatchAsync(
            MakeDto(period.Id, PayrollAdjustmentTargetingMode.AllActiveEmployees));

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Equal(2, result.Data!.RequestedCount);
        Assert.Equal(2, result.Data.CreatedCount);
        Assert.Equal(0, result.Data.SkippedDuplicateCount);

        var createdIds = result.Data.Created
            .Select(x => x.EmployeeId)
            .ToList();

        Assert.Contains(active.Id, createdIds);
        Assert.Contains(onLeave.Id, createdIds);
    }

    [Fact]
    public async Task AllMode_AllEmployeesIneligible_Rejected()
    {
        AddEmployee(
            "u1", "Resigned User",
            EmployeeStatus.Resigned, isActive: false);

        var period = AddPeriod();

        var result = await _service.CreateBatchAsync(
            MakeDto(period.Id, PayrollAdjustmentTargetingMode.AllActiveEmployees));

        Assert.False(result.Success);
        Assert.Equal(0, AdjustmentCount());
    }

    [Fact]
    public async Task SelectedMode_CreatesOnlyForSelectedEligibleEmployees()
    {
        var first = AddEmployee("u1", "First");
        var second = AddEmployee("u2", "Second");
        AddEmployee("u3", "Third");

        var period = AddPeriod();

        var result = await _service.CreateBatchAsync(
            MakeDto(
                period.Id,
                PayrollAdjustmentTargetingMode.SelectedEmployees,
                [first.Id, second.Id]));

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Equal(2, result.Data!.RequestedCount);
        Assert.Equal(2, result.Data.CreatedCount);

        var createdIds = result.Data.Created
            .Select(x => x.EmployeeId)
            .ToList();

        Assert.Equal(
            new[] { first.Id, second.Id },
            createdIds.OrderBy(x => x).ToArray());
    }

    [Fact]
    public async Task SelectedMode_EmptySelection_Rejected()
    {
        var period = AddPeriod();

        var result = await _service.CreateBatchAsync(
            MakeDto(
                period.Id,
                PayrollAdjustmentTargetingMode.SelectedEmployees,
                []));

        Assert.False(result.Success);
        Assert.Equal(0, AdjustmentCount());
    }

    [Fact]
    public async Task Batch_MissingTargetingMode_Rejected()
    {
        AddEmployee("u1", "Active User");
        var period = AddPeriod();

        var dto = MakeDto(
            period.Id,
            (PayrollAdjustmentTargetingMode)0);

        var result = await _service.CreateBatchAsync(dto);

        Assert.False(result.Success);
        Assert.Equal(0, AdjustmentCount());
    }

    [Fact]
    public async Task Batch_UnknownTargetingMode_Rejected()
    {
        AddEmployee("u1", "Active User");
        var period = AddPeriod();

        var dto = MakeDto(
            period.Id,
            (PayrollAdjustmentTargetingMode)99);

        var result = await _service.CreateBatchAsync(dto);

        Assert.False(result.Success);
        Assert.Equal(0, AdjustmentCount());
    }

    [Fact]
    public async Task AllMode_WithEmployeeIds_Rejected()
    {
        var employee = AddEmployee("u1", "Active User");
        var period = AddPeriod();

        var dto = MakeDto(
            period.Id,
            PayrollAdjustmentTargetingMode.AllActiveEmployees,
            [employee.Id]);

        var result = await _service.CreateBatchAsync(dto);

        Assert.False(result.Success);
        Assert.Equal(0, AdjustmentCount());
    }


    // =========================================================
    // Employee validation
    // =========================================================

    [Fact]
    public async Task SelectedMode_DuplicateIds_AreDeduplicated()
    {
        var first = AddEmployee("u1", "First");
        var second = AddEmployee("u2", "Second");

        var period = AddPeriod();

        var result = await _service.CreateBatchAsync(
            MakeDto(
                period.Id,
                PayrollAdjustmentTargetingMode.SelectedEmployees,
                [first.Id, first.Id, second.Id]));

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Equal(2, result.Data!.RequestedCount);
        Assert.Equal(2, result.Data.CreatedCount);
        Assert.Equal(2, AdjustmentCount());
    }

    [Fact]
    public async Task SelectedMode_ZeroId_Rejected()
    {
        var period = AddPeriod();

        var result = await _service.CreateBatchAsync(
            MakeDto(
                period.Id,
                PayrollAdjustmentTargetingMode.SelectedEmployees,
                [0]));

        Assert.False(result.Success);
        Assert.Equal(0, AdjustmentCount());
    }

    [Fact]
    public async Task SelectedMode_NonexistentId_Rejected_NoRowsPersisted()
    {
        AddEmployee("u1", "Active User");
        var period = AddPeriod();

        var result = await _service.CreateBatchAsync(
            MakeDto(
                period.Id,
                PayrollAdjustmentTargetingMode.SelectedEmployees,
                [99999]));

        Assert.False(result.Success);
        Assert.Contains("99999", result.Message);
        Assert.Equal(0, AdjustmentCount());
    }

    [Fact]
    public async Task SelectedMode_InactiveId_Rejected()
    {
        var inactive = AddEmployee(
            "u1", "Resigned User",
            EmployeeStatus.Resigned, isActive: false);

        var period = AddPeriod();

        var result = await _service.CreateBatchAsync(
            MakeDto(
                period.Id,
                PayrollAdjustmentTargetingMode.SelectedEmployees,
                [inactive.Id]));

        Assert.False(result.Success);
        Assert.Equal(0, AdjustmentCount());
    }

    [Fact]
    public async Task SelectedMode_MixedValidAndInactive_RejectsEntireRequest()
    {
        var active = AddEmployee("u1", "Active User");
        var inactive = AddEmployee(
            "u2", "Deactivated User",
            EmployeeStatus.Deactivated, isActive: false);

        var period = AddPeriod();

        var result = await _service.CreateBatchAsync(
            MakeDto(
                period.Id,
                PayrollAdjustmentTargetingMode.SelectedEmployees,
                [active.Id, inactive.Id]));

        Assert.False(result.Success);
        Assert.Equal(0, AdjustmentCount());
    }

    [Fact]
    public async Task SelectedMode_MixedValidAndMissing_RejectsEntireRequest()
    {
        var active = AddEmployee("u1", "Active User");

        var period = AddPeriod();

        var result = await _service.CreateBatchAsync(
            MakeDto(
                period.Id,
                PayrollAdjustmentTargetingMode.SelectedEmployees,
                [active.Id, 99999]));

        Assert.False(result.Success);
        Assert.Equal(0, AdjustmentCount());
    }

    [Fact]
    public async Task SelectedMode_OnLeaveWithIsActiveTrue_Accepted()
    {
        var onLeave = AddEmployee(
            "u1", "On Leave User",
            EmployeeStatus.OnLeave, isActive: true);

        var period = AddPeriod();

        var result = await _service.CreateBatchAsync(
            MakeDto(
                period.Id,
                PayrollAdjustmentTargetingMode.SelectedEmployees,
                [onLeave.Id]));

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Equal(1, result.Data!.CreatedCount);
        Assert.Equal(onLeave.Id, result.Data.Created[0].EmployeeId);
    }

    [Fact]
    public async Task AllMode_SoftDeletedEmployee_Excluded()
    {
        AddEmployee("u1", "Active User");
        AddEmployee(
            "u2", "Deleted User",
            EmployeeStatus.Active, isActive: true, isDeleted: true);

        var period = AddPeriod();

        var result = await _service.CreateBatchAsync(
            MakeDto(period.Id, PayrollAdjustmentTargetingMode.AllActiveEmployees));

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Equal(1, result.Data!.RequestedCount);
        Assert.Equal(1, result.Data.CreatedCount);
    }

    [Fact]
    public async Task SelectedMode_SoftDeletedId_Rejected()
    {
        var deleted = AddEmployee(
            "u1", "Deleted User",
            EmployeeStatus.Active, isActive: true, isDeleted: true);

        var period = AddPeriod();

        var result = await _service.CreateBatchAsync(
            MakeDto(
                period.Id,
                PayrollAdjustmentTargetingMode.SelectedEmployees,
                [deleted.Id]));

        Assert.False(result.Success);
        Assert.Equal(0, AdjustmentCount());
    }


    // =========================================================
    // Salary component
    // =========================================================

    [Fact]
    public async Task NullSalaryComponentId_Accepted_AndPreserved()
    {
        AddEmployee("u1", "Active User");
        var period = AddPeriod();

        var dto = MakeDto(
            period.Id,
            PayrollAdjustmentTargetingMode.AllActiveEmployees);
        dto.SalaryComponentId = null;

        var result = await _service.CreateBatchAsync(dto);

        Assert.True(result.Success);

        var stored = await _context.PayrollAdjustments
            .AsNoTracking()
            .SingleAsync();

        Assert.Null(stored.SalaryComponentId);
    }

    [Fact]
    public async Task ValidSalaryComponentId_Accepted()
    {
        AddEmployee("u1", "Active User");
        var period = AddPeriod();
        var component = AddSalaryComponent();

        var result = await _service.CreateBatchAsync(
            MakeDto(
                period.Id,
                PayrollAdjustmentTargetingMode.AllActiveEmployees,
                salaryComponentId: component.Id));

        Assert.True(result.Success);

        var stored = await _context.PayrollAdjustments
            .AsNoTracking()
            .SingleAsync();

        Assert.Equal(component.Id, stored.SalaryComponentId);
    }

    [Fact]
    public async Task InvalidSalaryComponentId_Rejected()
    {
        AddEmployee("u1", "Active User");
        var period = AddPeriod();

        var result = await _service.CreateBatchAsync(
            MakeDto(
                period.Id,
                PayrollAdjustmentTargetingMode.AllActiveEmployees,
                salaryComponentId: 99999));

        Assert.False(result.Success);
        Assert.Contains("Salary component not found", result.Message);
        Assert.Equal(0, AdjustmentCount());
    }


    // =========================================================
    // Duplicate and persistence behavior
    // =========================================================

    [Fact]
    public async Task ExistingUnappliedDuplicate_SkippedAndReported()
    {
        var employee = AddEmployee("u1", "Active User");
        var period = AddPeriod();

        SeedAdjustment(
            employee.Id, period.Id, "Batch Bonus", AdjustmentType.Bonus);

        var result = await _service.CreateBatchAsync(
            MakeDto(period.Id, PayrollAdjustmentTargetingMode.AllActiveEmployees));

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Equal(1, result.Data!.RequestedCount);
        Assert.Equal(0, result.Data.CreatedCount);
        Assert.Equal(1, result.Data.SkippedDuplicateCount);
        Assert.Single(result.Data.Skipped);
        Assert.Equal(employee.Id, result.Data.Skipped[0].EmployeeId);
        Assert.False(string.IsNullOrWhiteSpace(result.Data.Skipped[0].Reason));
        Assert.Equal(1, AdjustmentCount());
    }

    [Fact]
    public async Task AppliedAdjustment_DoesNotBlockNewAdjustment()
    {
        var employee = AddEmployee("u1", "Active User");
        var period = AddPeriod();

        SeedAdjustment(
            employee.Id, period.Id, "Batch Bonus", AdjustmentType.Bonus,
            isApplied: true);

        var result = await _service.CreateBatchAsync(
            MakeDto(period.Id, PayrollAdjustmentTargetingMode.AllActiveEmployees));

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Equal(1, result.Data!.CreatedCount);
        Assert.Equal(0, result.Data.SkippedDuplicateCount);
        Assert.Equal(2, AdjustmentCount());
    }

    [Fact]
    public async Task Counts_CreatedAndSkipped_AreCorrect()
    {
        var first = AddEmployee("u1", "First");
        var second = AddEmployee("u2", "Second");
        var third = AddEmployee("u3", "Third");

        var period = AddPeriod();

        SeedAdjustment(
            second.Id, period.Id, "Batch Bonus", AdjustmentType.Bonus);

        var result = await _service.CreateBatchAsync(
            MakeDto(
                period.Id,
                PayrollAdjustmentTargetingMode.SelectedEmployees,
                [first.Id, second.Id, third.Id]));

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Equal(3, result.Data!.RequestedCount);
        Assert.Equal(2, result.Data.CreatedCount);
        Assert.Equal(1, result.Data.SkippedDuplicateCount);
        Assert.Equal(second.Id, result.Data.Skipped[0].EmployeeId);
        Assert.Contains("2 adjustment(s) created", result.Message);
        Assert.Contains("1 skipped", result.Message);
    }

    [Fact]
    public async Task AllTargetsDuplicate_ReturnsSuccessWithZeroCreated()
    {
        var employee = AddEmployee("u1", "Active User");
        var period = AddPeriod();

        SeedAdjustment(
            employee.Id, period.Id, "Batch Bonus", AdjustmentType.Bonus);

        var result = await _service.CreateBatchAsync(
            MakeDto(
                period.Id,
                PayrollAdjustmentTargetingMode.SelectedEmployees,
                [employee.Id]));

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Equal(0, result.Data!.CreatedCount);
        Assert.Equal(1, result.Data.SkippedDuplicateCount);
        Assert.Empty(result.Data.Created);
        Assert.Single(result.Data.Skipped);
        Assert.Equal(1, AdjustmentCount());
    }

    [Fact]
    public async Task ValidationFailure_PersistsNoPartialRecords()
    {
        var active = AddEmployee("u1", "Active User");
        var inactive = AddEmployee(
            "u2", "Suspended User",
            EmployeeStatus.Suspended, isActive: false);

        var period = AddPeriod();

        var result = await _service.CreateBatchAsync(
            MakeDto(
                period.Id,
                PayrollAdjustmentTargetingMode.SelectedEmployees,
                [active.Id, inactive.Id]));

        Assert.False(result.Success);
        Assert.Equal(0, AdjustmentCount());
    }


    // =========================================================
    // Period validation
    // =========================================================

    [Fact]
    public async Task ClosedPeriod_Rejected()
    {
        AddEmployee("u1", "Active User");
        var period = AddPeriod(status: PayrollPeriodStatus.Closed);

        var result = await _service.CreateBatchAsync(
            MakeDto(period.Id, PayrollAdjustmentTargetingMode.AllActiveEmployees));

        Assert.False(result.Success);
        Assert.Contains("closed payroll period", result.Message);
        Assert.Equal(0, AdjustmentCount());
    }

    [Fact]
    public async Task MissingPeriod_Rejected()
    {
        AddEmployee("u1", "Active User");

        var result = await _service.CreateBatchAsync(
            MakeDto(99999, PayrollAdjustmentTargetingMode.AllActiveEmployees));

        Assert.False(result.Success);
        Assert.Contains("Payroll period not found", result.Message);
        Assert.Equal(0, AdjustmentCount());
    }


    // =========================================================
    // Preserved input validation
    // =========================================================

    [Fact]
    public async Task EmptyTitle_Rejected()
    {
        AddEmployee("u1", "Active User");
        var period = AddPeriod();

        var dto = MakeDto(
            period.Id, PayrollAdjustmentTargetingMode.AllActiveEmployees);
        dto.Title = "";

        var result = await _service.CreateBatchAsync(dto);

        Assert.False(result.Success);
        Assert.Equal(0, AdjustmentCount());
    }

    [Fact]
    public async Task NonPositiveAmount_Rejected()
    {
        AddEmployee("u1", "Active User");
        var period = AddPeriod();

        var dto = MakeDto(
            period.Id, PayrollAdjustmentTargetingMode.AllActiveEmployees);
        dto.Amount = 0;

        var result = await _service.CreateBatchAsync(dto);

        Assert.False(result.Success);
        Assert.Equal(0, AdjustmentCount());
    }

    [Fact]
    public async Task InvalidAdjustmentType_Rejected()
    {
        AddEmployee("u1", "Active User");
        var period = AddPeriod();

        var dto = MakeDto(
            period.Id, PayrollAdjustmentTargetingMode.AllActiveEmployees);
        dto.Type = (AdjustmentType)0;

        var result = await _service.CreateBatchAsync(dto);

        Assert.False(result.Success);
        Assert.Equal(0, AdjustmentCount());
    }


    // =========================================================
    // Legacy endpoint shim (controller-level)
    // =========================================================

    [Fact]
    public async Task LegacyAllEmployees_MissingMode_PinsAllActiveEmployees()
    {
        var active = AddEmployee("u1", "Active User");
        AddEmployee(
            "u2", "Resigned User",
            EmployeeStatus.Resigned, isActive: false);

        var period = AddPeriod();

        var dto = MakeDto(
            period.Id, (PayrollAdjustmentTargetingMode)0);

        var response = await _controller.CreateForAllEmployees(
            dto, CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(response);
        var payload = Assert.IsType<Result<BatchAdjustmentResultDto>>(
            ok.Value);

        Assert.True(payload.Success);
        Assert.NotNull(payload.Data);
        Assert.Equal(
            PayrollAdjustmentTargetingMode.AllActiveEmployees,
            payload.Data!.TargetingMode);
        Assert.Equal(1, payload.Data.CreatedCount);

        var stored = await _context.PayrollAdjustments
            .AsNoTracking()
            .SingleAsync();

        Assert.Equal(active.Id, stored.EmployeeId);
    }

    [Fact]
    public async Task LegacyAllEmployees_ExplicitSelectedMode_Rejected()
    {
        var employee = AddEmployee("u1", "Active User");
        var period = AddPeriod();

        var dto = MakeDto(
            period.Id,
            PayrollAdjustmentTargetingMode.SelectedEmployees,
            [employee.Id]);

        var response = await _controller.CreateForAllEmployees(
            dto, CancellationToken.None);

        var badRequest = Assert.IsType<BadRequestObjectResult>(response);
        var payload = Assert.IsType<Result<BatchAdjustmentResultDto>>(
            badRequest.Value);

        Assert.False(payload.Success);
        Assert.Contains("all-employees", payload.Message);
        Assert.Equal(0, AdjustmentCount());
    }

    [Fact]
    public async Task LegacyAllEmployees_WithEmployeeIds_Rejected()
    {
        var employee = AddEmployee("u1", "Active User");
        var period = AddPeriod();

        var dto = MakeDto(
            period.Id, (PayrollAdjustmentTargetingMode)0,
            [employee.Id]);

        var response = await _controller.CreateForAllEmployees(
            dto, CancellationToken.None);

        var badRequest = Assert.IsType<BadRequestObjectResult>(response);
        Assert.Equal(0, AdjustmentCount());
    }

    [Fact]
    public async Task BatchEndpoint_MissingMode_ReturnsBadRequest()
    {
        AddEmployee("u1", "Active User");
        var period = AddPeriod();

        var dto = MakeDto(
            period.Id, (PayrollAdjustmentTargetingMode)0);

        var response = await _controller.CreateBatch(
            dto, CancellationToken.None);

        var badRequest = Assert.IsType<BadRequestObjectResult>(response);
        var payload = Assert.IsType<Result<BatchAdjustmentResultDto>>(
            badRequest.Value);

        Assert.False(payload.Success);
        Assert.Equal(0, AdjustmentCount());
    }

    [Fact]
    public async Task BatchEndpoint_SelectedMode_ReturnsOkWithResult()
    {
        var employee = AddEmployee("u1", "Active User");
        var period = AddPeriod();

        var dto = MakeDto(
            period.Id,
            PayrollAdjustmentTargetingMode.SelectedEmployees,
            [employee.Id]);

        var response = await _controller.CreateBatch(
            dto, CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(response);
        var payload = Assert.IsType<Result<BatchAdjustmentResultDto>>(
            ok.Value);

        Assert.True(payload.Success);
        Assert.Equal(1, payload.Data!.CreatedCount);
        Assert.Equal(employee.Id, payload.Data.Created[0].EmployeeId);
        Assert.Equal("Active User", payload.Data.Created[0].EmployeeName);
    }
}
