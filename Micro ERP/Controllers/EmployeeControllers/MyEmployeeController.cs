using Micro_ERP.Filters;
using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Mappings;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Authorization.Auth.DTOs;
using MicroERP.Application.Features.Authorization.Auth.Interfaces;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs.Report;
using MicroERP.Application.Features.Employees.Interfaces;
using MicroERP.Application.Features.Leaves.EmployeeLeaveBalances.Interfaces;
using MicroERP.Application.Features.Payrolls.Interfaces;
using MicroERP.Application.Features.Payrolls.EmployeeBankAccounts.Interfaces;
using MicroERP.Application.Features.Payrolls.Reports.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Micro_ERP.Controllers.EmployeeControllers;

[Route("api/my-employee")]
[ApiController]
[Authorize]
public class MyEmployeeController : BaseApiController
{
    private readonly IMyAttendanceQueries _queries;
    private readonly IAttendanceExcelExportService _attendanceExcelExport;
    private readonly IEmployeeQueries _employee;
    private readonly IEmployeeProfilePhotoService _employeeProfilePhotoService;
    private readonly IAuditService _auditService;
    private readonly IdentityService _authService;
    private readonly IEmployeeLeaveBalanceQueries _leaveBalanceQueries;
    private readonly IPayrollQueries _payrollQueries;
    private readonly IMyPayslipPdfService _myPayslipPdf;
    private readonly IEmployeeBankAccountService _bankAccounts;

    public MyEmployeeController(
        IMyAttendanceQueries queries,
        IAttendanceExcelExportService attendanceExcelExport,
        IEmployeeQueries employee,
        IEmployeeProfilePhotoService employeeProfilePhotoService,
        IAuditService auditService,
        IdentityService authService,
        IEmployeeLeaveBalanceQueries leaveBalanceQueries,
        IPayrollQueries payrollQueries,
        IMyPayslipPdfService myPayslipPdf,
        IEmployeeBankAccountService bankAccounts)
    {
        _queries = queries;
        _attendanceExcelExport = attendanceExcelExport;
        _employee = employee;
        _employeeProfilePhotoService = employeeProfilePhotoService;
        _auditService = auditService;
        _authService = authService;
        _leaveBalanceQueries = leaveBalanceQueries;
        _payrollQueries = payrollQueries;
        _myPayslipPdf = myPayslipPdf;
        _bankAccounts = bankAccounts;
    }


    //================ PROFILE =================

    [HttpGet("profile")]
    [Authorize(Policy = EmployeePermissions.Profile.View)]
    public async Task<IActionResult> GetMyProfile(
        CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();

        var employee =
            await _employee.GetByUserIdAsync(userId);

        if (employee is null)
            return NotFound("Employee profile not found.");

        return Ok(employee.ToDto());
    }


    //================ PROFILE PHOTO =================

    [HttpGet("profile/photo")]
    [Authorize(Policy = EmployeePermissions.Profile.View)]
    public async Task<IActionResult> GetMyProfilePhoto(
        CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();

        var employee =
            await _employee.GetByUserIdAsync(userId);

        if (employee is null)
            return NotFound("Employee profile not found.");

        var result =
            await _employeeProfilePhotoService.GetPhotoAsync(
                employee.Id,
                cancellationToken);

        if (!result.Success || result.Data is null)
            return NotFound(result);

        return File(
            result.Data.Stream,
            result.Data.ContentType);
    }

    [HttpPut("profile/photo")]
    [Authorize(Policy = EmployeePermissions.Profile.View)]
    public async Task<IActionResult> SetMyProfilePhoto(
        IFormFile file,
        CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();

        var employee =
            await _employee.GetByUserIdAsync(userId);

        if (employee is null)
            return NotFound("Employee profile not found.");

        var result =
            await _employeeProfilePhotoService.SetPhotoAsync(
                employee.Id,
                file,
                cancellationToken);

        if (!result.Success)
            return BadRequest(result);

        return Ok(result);
    }

    [HttpDelete("profile/photo")]
    [Authorize(Policy = EmployeePermissions.Profile.View)]
    public async Task<IActionResult> RemoveMyProfilePhoto(
        CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();

        var employee =
            await _employee.GetByUserIdAsync(userId);

        if (employee is null)
            return NotFound("Employee profile not found.");

        var result =
            await _employeeProfilePhotoService.RemovePhotoAsync(
                employee.Id,
                cancellationToken);

        if (!result.Success)
            return BadRequest(result);

        return Ok(result);
    }


    //================ LEAVE BALANCE =================

    [HttpGet("leave-balance")]
    [Authorize(Policy = EmployeePermissions.Profile.MyLeaveBalance)]
    public async Task<IActionResult> GetMyLeaveBalance(
        [FromQuery] int? year,
        CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();

        var employee =
            await _employee.GetByUserIdAsync(userId);

        if (employee is null)
            return NotFound("Employee profile not found.");

        var balanceYear = year ?? DateTime.UtcNow.Year;

        var balances = await _leaveBalanceQueries
            .GetByEmployeeIdAsync(
                employee.Id,
                balanceYear,
                cancellationToken);

        return Ok(balances.Select(x => x.ToDto()).ToList());
    }


    //================ ATTENDANCE =================

    [HttpGet("attendance")]
    [Authorize(Policy = EmployeePermissions.Profile.MyAttendance)]
    public async Task<IActionResult> GetMyAttendance(
        [FromQuery] AttendanceFilterDto filter,
        CancellationToken cancellationToken)
    {
        var result =
            await _queries.GetMyAttendanceAsync(
                filter,
                GetCurrentUserId(),
                cancellationToken);

        return Ok(result);
    }

    [HttpGet("attendance/{date}")]
    [Authorize(Policy = EmployeePermissions.Profile.MyAttendance)]
    public async Task<IActionResult> GetMyAttendanceByDate(
        DateOnly date,
        CancellationToken cancellationToken)
    {
        var result =
            await _queries.GetMyAttendanceByDateAsync(
                date,
                GetCurrentUserId(),
                cancellationToken);

        return Ok(result);
    }

    [HttpGet("attendance/monthly-summary")]
    [Authorize(Policy = EmployeePermissions.Profile.MyAttendance)]
    public async Task<IActionResult> GetMyMonthlySummary(
        [FromQuery] int month,
        [FromQuery] int year,
        CancellationToken cancellationToken)
    {
        var result =
            await _queries.GetMyMonthlySummaryAsync(
                month,
                year,
                GetCurrentUserId(),
                cancellationToken);

        return Ok(result);
    }


    //================ PERFORMANCE =================

    [HttpGet("performance")]
    [Authorize(Policy = EmployeePermissions.Profile.MyAttendance)]
    public async Task<IActionResult> GetMyPerformance(
        [FromQuery] int month,
        [FromQuery] int year,
        CancellationToken cancellationToken)
    {
        var result =
            await _queries.GetMyPerformanceAsync(
                month,
                year,
                GetCurrentUserId(),
                cancellationToken);

        return Ok(result);
    }

    [HttpGet("performance/history")]
    [Authorize(Policy = EmployeePermissions.Profile.MyAttendance)]
    public async Task<IActionResult> GetMyPerformanceHistory(
        CancellationToken cancellationToken)
    {
        var result =
            await _queries.GetMyPerformanceHistoryAsync(
                GetCurrentUserId(),
                cancellationToken);

        return Ok(result);
    }


    //================ EXPORTS =================

    [HttpGet("attendance/export")]
    [Authorize(Policy = EmployeePermissions.Profile.MyAttendance)]
    public async Task<IActionResult> ExportMyAttendance(
        [FromQuery] AttendanceFilterDto filter,
        CancellationToken cancellationToken)
    {
        var result =
            await _attendanceExcelExport.ExportMyAttendanceAsync(
                filter,
                cancellationToken);

        if (!result.Success)
            return BadRequest(result.Message);

        if (result.Data == null || result.Data.Length == 0)
            return BadRequest("Failed to generate attendance Excel file.");

        var userId = GetCurrentUserId();
        var employee =
            await _employee.GetByUserIdAsync(userId);

        if (employee is null)
            return BadRequest("Failed to generate attendance Excel file.");

        var employeeName = SanitizeFileName(employee.User.FullName);
        var month = filter.DateFrom?.Month ?? DateTime.UtcNow.Month;
        var year = filter.DateFrom?.Year ?? DateTime.UtcNow.Year;
        var monthName = GetMonthName(month);
        var fileName = $"Attendance_{employeeName}_From:{monthName}-{year}.xlsx";

        return File(
            result.Data,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            fileName);
    }

    [HttpGet("performance/export")]
    [Authorize(Policy = EmployeePermissions.Profile.MyAttendance)]
    public async Task<IActionResult> ExportMyPerformance(
        [FromQuery] int year,
        [FromQuery] int month,
        CancellationToken cancellationToken)
    {
        var result =
            await _attendanceExcelExport.ExportMyPerformanceAsync(
                year,
                month,
                cancellationToken);

        if (!result.Success)
            return BadRequest(result.Message);

        if (result.Data == null || result.Data.Length == 0)
            return BadRequest("Failed to generate performance Excel file.");

        var userId = GetCurrentUserId();
        var employee =
            await _employee.GetByUserIdAsync(userId);

        if (employee is null)
            return BadRequest("Failed to generate performance Excel file.");

        var employeeName = SanitizeFileName(employee.User.FullName);
        var monthName = GetMonthName(month);
        var fileName = $"Performance_{employeeName}_From:{monthName}-{year}.xlsx";

        return File(
            result.Data,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            fileName);
    }


    //================ PAYSLIPS =================

    [HttpGet("payslips")]
    [Authorize(Policy = EmployeePermissions.Payslip.My)]
    public async Task<IActionResult> GetMyPayslips(
        CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();

        var employee =
            await _employee.GetByUserIdAsync(userId);

        if (employee is null)
            return NotFound("Employee profile not found.");

        var payslips =
            await _payrollQueries.GetMyPayslipsAsync(
                employee.Id,
                cancellationToken);

        return Ok(payslips);
    }

    [HttpGet("payslips/{payrollId:int}")]
    [Authorize(Policy = EmployeePermissions.Payslip.My)]
    [NoStore]
    public async Task<IActionResult> GetMyPayslip(
        int payrollId,
        CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();

        var employee =
            await _employee.GetByUserIdAsync(userId);

        if (employee is null)
            return NotFound("Employee profile not found.");

        var payslip =
            await _payrollQueries.GetMyPayslipAsync(
                employee.Id,
                payrollId,
                cancellationToken);

        if (payslip is null)
            return NotFound("Payslip not found.");

        return Ok(payslip);
    }

    [HttpGet("payslips/{payrollId:int}/pdf")]
    [Authorize(Policy = EmployeePermissions.Payslip.My)]
    [NoStore]
    public async Task<IActionResult> DownloadMyPayslipPdf(
        int payrollId,
        CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();

        var employee =
            await _employee.GetByUserIdAsync(userId);

        if (employee is null)
            return NotFound("Employee profile not found.");

        var file =
            await _myPayslipPdf.GenerateAsync(
                employee.Id,
                payrollId,
                cancellationToken);

        if (file is null)
            return NotFound("Payslip not found.");

        var fileName =
            SanitizeFileName(
                $"Payslip-{employee.User.FullName}-{payrollId}.pdf");

        return File(
            file,
            "application/pdf",
            fileName);
    }


    //================ ACTIVITY =================

    [HttpGet("activity")]
    [Authorize(Policy = EmployeePermissions.Profile.MyActivity)]
    public async Task<IActionResult> GetMyActivity(
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var userId = GetCurrentUserId();

        var result =
            await _auditService.GetByUserIdAsync(
                userId, pageNumber, pageSize, cancellationToken);

        if (!result.Success)
            return BadRequest(result);

        return Ok(result);
    }


    //================ BANK ACCOUNTS =================

    [HttpGet("bank-accounts")]
    [Authorize(Policy = EmployeePermissions.BankAccount.My)]
    [NoStore]
    public async Task<IActionResult> GetMyBankAccounts(
        CancellationToken cancellationToken)
    {
        var result =
            await _bankAccounts.GetMyBankAccountsAsync(
                GetCurrentUserId(),
                cancellationToken);

        if (!result.Success)
            return BadRequest(result);

        return Ok(result);
    }


    //================ CHANGE PASSWORD =================

    [HttpPut("change-password")]
    [Authorize(Policy = EmployeePermissions.Profile.ChangePassword)]
    public async Task<IActionResult> ChangePassword(
        [FromBody] ChangePasswordDto dto,
        CancellationToken cancellationToken)
    {
        dto.UserId = GetCurrentUserId();

        var result =
            await _authService.ChangePasswordAsync(dto);

        if (!result.Success)
            return BadRequest(result);

        return Ok(result);
    }


    //================ HELPERS =================

    private static string SanitizeFileName(string value)
    {
        foreach (var character in Path.GetInvalidFileNameChars())
        {
            value = value.Replace(character, '_');
        }

        return value.Trim();
    }

    private static string GetMonthName(int month)
    {
        return month switch
        {
            1 => "January",
            2 => "February",
            3 => "March",
            4 => "April",
            5 => "May",
            6 => "June",
            7 => "July",
            8 => "August",
            9 => "September",
            10 => "October",
            11 => "November",
            12 => "December",
            _ => month.ToString()
        };
    }
}
