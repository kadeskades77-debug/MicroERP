using MicroERP.Application.Authorization.Permissions;
using Micro_ERP.Controllers;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Employees.DTOs;
using MicroERP.Application.Features.Employees.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;


namespace Micro_ERP.Controllers.EmployeeControllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class EmployeeController : BaseApiController
{
    private readonly IEmployeeService _employeeService;
    private readonly IEmployeeProfilePhotoService _employeeProfilePhotoService;
    private readonly ICurrentUserService _currentUser;

    public EmployeeController(
        IEmployeeService employeeService,
        IEmployeeProfilePhotoService employeeProfilePhotoService,
        ICurrentUserService currentUser)
    {
        _employeeService = employeeService;
        _employeeProfilePhotoService = employeeProfilePhotoService;
        _currentUser = currentUser;
    }


    // =========================================================
    // Get All
    // =========================================================

    [HttpGet]
    [Authorize(Policy = HRPermissions.Employee.View)]
    public async Task<IActionResult> GetAll(
        [FromQuery] EmployeeFilterDto? filter = null)
    {
        var result =
            await _employeeService.GetAllAsync(filter);

        return HandleResult(result);
    }


    // =========================================================
    // Get Deleted
    // =========================================================

    [HttpGet("deleted")]
    [Authorize(Policy = HRPermissions.Employee.View)]
    public async Task<IActionResult> GetDeleted()
    {
        var result =
            await _employeeService.GetDeletedAsync();

        return HandleResult(result);
    }

    // =========================================================
    // Get By Id
    // =========================================================

    [HttpGet("{id:int}")]
    [Authorize(Policy = HRPermissions.Employee.View)]
    public async Task<IActionResult> GetById(int id,
        CancellationToken cancellationToken)
    {
        var result =
            await _employeeService.GetByIdAsync(
                id,
                cancellationToken);

        return HandleResult(result);
    }


    // =========================================================
    // Create
    // =========================================================

    [HttpPost]
    [Authorize(Policy = HRPermissions.Employee.Create)]
    public async Task<IActionResult> Create(
        CreateEmployeeDto dto,
        CancellationToken cancellationToken)
    {
        var result =
            await _employeeService.CreateAsync(
                dto,
                cancellationToken);

        if (!result.Success)
            return HandleResult(result);

        return CreatedAtAction(
            nameof(GetById),
            new { id = result.Data!.EmployeeId },
            result);
    }


    // =========================================================
    // Transfer Department
    // =========================================================

    [HttpPut("{id:int}/transfer")]
    [Authorize(Policy = HRPermissions.EmployeeDepartment.Transfer)]
    public async Task<IActionResult> Transfer(int id,
        TransferEmployeeDto dto,
        CancellationToken cancellationToken)
    {
        var result =
            await _employeeService.TransferEmployeeAsync(
                id,
                dto,
                cancellationToken);

        return HandleResult(result);
    }


    // =========================================================
    // Update Salary
    // =========================================================

    [HttpPut("{id:int}/salary")]
    [Authorize(Policy = HRPermissions.EmployeeSalary.Update)]
    public async Task<IActionResult> UpdateSalary(int id,
        UpdateEmployeeSalaryDto dto,
        CancellationToken cancellationToken)
    {
        var result =
            await _employeeService.UpdateSalaryAsync(
                id,
                dto,
                cancellationToken);

        return HandleResult(result);
    }


    // =========================================================
    // Update Employee
    // =========================================================

    [HttpPatch("{id:int}")]
    [Authorize(Policy = HRPermissions.Employee.Update)]
    public async Task<IActionResult> Update(int id,
        UpdateEmployeeDto dto,
        CancellationToken cancellationToken)
    {
        var result =
            await _employeeService.UpdateAsync(
                id,
                dto,
                cancellationToken);

        return HandleResult(result);
    }


    // =========================================================
    // Delete Employee
    // =========================================================

    [HttpDelete("{id:int}")]
    [Authorize(Policy = HRPermissions.Employee.Delete)]
    public async Task<IActionResult> Delete(int id,
        CancellationToken cancellationToken)
    {
        var result =
            await _employeeService.DeleteAsync(
                id,
                cancellationToken);

        return HandleResult(result);
    }


    // =========================================================
    // Restore Employee
    // =========================================================

    [HttpPatch("{id:int}/restore")]
    [Authorize(Policy = HRPermissions.Employee.Delete)]
    public async Task<IActionResult> Restore(int id,
        CancellationToken cancellationToken)
    {
        var result =
            await _employeeService.RestoreAsync(
                id,
                cancellationToken);

        return HandleResult(result);
    }




    // =========================================================
    // ChangeStatus Employee
    // =========================================================


    [HttpPatch("{id:int}/status")]
    [Authorize(Policy = HRPermissions.Employee.Update)]
    public async Task<IActionResult> ChangeStatus(
    int id,
    ChangeEmployeeStatusDto dto,
    CancellationToken cancellationToken)
    {
        var result =
            await _employeeService.ChangeStatusAsync(
                id,
                dto,
                cancellationToken);

        return HandleResult(result);
    }



    // =========================================================
    // Assign Work Schedule To Employee
    // =========================================================

    [HttpPut("{id:int}/work-schedule")]
    [Authorize(Policy = HRPermissions.Employee.Update)]
    public async Task<IActionResult> AssignWorkSchedule(
        int id,
        int workScheduleId,
        CancellationToken cancellationToken)
    {
        var result =
            await _employeeService
                .AssignWorkScheduleToEmployeeAsync(
                    id,
                    workScheduleId,
                    cancellationToken);

        return HandleResult(result);
    }


    // =========================================================
    // Assign Work Schedule To Department
    // =========================================================

    [HttpPut("department/{departmentId:int}/work-schedule")]
    [Authorize(Policy = HRPermissions.Employee.Update)]
    public async Task<IActionResult> AssignWorkScheduleToDepartment(
        int departmentId,
        int workScheduleId,
        CancellationToken cancellationToken)
    {
        var result =
            await _employeeService
                .AssignWorkScheduleToDepartmentAsync(
                    departmentId,
                    workScheduleId,
                    cancellationToken);

        return HandleResult(result);
    }


    // =========================================================
    // Unassign Work Schedule From Employee
    // =========================================================

    [HttpDelete("{id:int}/work-schedule")]
    [Authorize(Policy = HRPermissions.Employee.Update)]
    public async Task<IActionResult> UnassignWorkSchedule(
        int id,
        CancellationToken cancellationToken)
    {
        var result =
            await _employeeService
                .UnassignWorkScheduleAsync(
                    id,
                    cancellationToken);

        return HandleResult(result);
    }


    // =========================================================
    // Get Current User's Employee Profile
    // =========================================================

    [HttpGet("me")]
    [Authorize(Policy = HRPermissions.Employee.View)]
    public async Task<IActionResult> GetMe(
        CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId;
        if (string.IsNullOrWhiteSpace(userId))
            return Unauthorized();

        var employees = await _employeeService.GetAllAsync();

        if (!employees.Success || employees.Data == null)
            return HandleResult(employees);

        var employee = employees.Data.FirstOrDefault(
            e => e.UserId == userId);

        if (employee == null)
            return NotFound("Employee profile not found for current user.");

        return Ok(Result<EmployeeListDto>.Succeeded(employee));
    }

    // =========================================================
    // Employee Lookup
    // =========================================================

    [HttpGet("lookup")]
    [Authorize(Policy = HRPermissions.Employee.View)]
    public async Task<IActionResult> Lookup(
        CancellationToken cancellationToken)
    {
        var result =
            await _employeeService.GetLookupAsync(
                cancellationToken);

        return HandleResult(result);
    }


    // =========================================================
    // Get Employee Profile Photo
    // =========================================================

    [HttpGet("{id:int}/profile-photo")]
    [Authorize(Policy = HRPermissions.Employee.View)]
    public async Task<IActionResult> GetProfilePhoto(
        int id,
        CancellationToken cancellationToken)
    {
        var result =
            await _employeeProfilePhotoService.GetPhotoAsync(
                id,
                cancellationToken);

        if (!result.Success || result.Data is null)
            return NotFound(result);

        return File(
            result.Data.Stream,
            result.Data.ContentType);
    }


    // =========================================================
    // Set Employee Profile Photo
    // =========================================================

    [HttpPut("{id:int}/profile-photo")]
    [Authorize(Policy = HRPermissions.Employee.Update)]
    public async Task<IActionResult> SetProfilePhoto(
        int id,
        IFormFile file,
        CancellationToken cancellationToken)
    {
        var result =
            await _employeeProfilePhotoService.SetPhotoAsync(
                id,
                file,
                cancellationToken);

        return HandleResult(result);
    }


    // =========================================================
    // Remove Employee Profile Photo
    // =========================================================

    [HttpDelete("{id:int}/profile-photo")]
    [Authorize(Policy = HRPermissions.Employee.Update)]
    public async Task<IActionResult> RemoveProfilePhoto(
        int id,
        CancellationToken cancellationToken)
    {
        var result =
            await _employeeProfilePhotoService.RemovePhotoAsync(
                id,
                cancellationToken);

        return HandleResult(result);
    }
}

