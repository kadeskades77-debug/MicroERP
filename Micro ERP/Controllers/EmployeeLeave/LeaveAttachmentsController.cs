using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Features.Documents.LeaveDocuments.DTOS;
using MicroERP.Application.Features.Documents.LeaveDocuments.Interfaces;
using MicroERP.Application.Common.Files.Interfaces;
using MicroERP.Domin.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Micro_ERP.Controllers.EmployeeLeave;

[Route("api/[controller]")]
[ApiController]
public class LeaveAttachmentsController : ControllerBase
{
    private readonly ILeaveAttachmentService _service;


    public LeaveAttachmentsController(
        ILeaveAttachmentService service)
    {
        _service = service;
    }


    [HttpPost("employee-leave/{leaveId:int}")]
    [Authorize(Policy = HRPermissions.EmployeeLeave.Create)]
    public async Task<IActionResult> UploadEmployeeLeaveAttachment(int leaveId,
        [FromForm] UploadLeaveAttachmentDto dto,
        CancellationToken cancellationToken)
    {
        var result = await _service.UploadEmployeeLeaveAsync(
            leaveId,
            dto,
            cancellationToken);


        if (!result.Success)
            return BadRequest(result);


        return Ok(result);
    }



    [HttpPost("special-leave/{leaveId:int}")]
    [Authorize(Policy = HRPermissions.EmployeeSpecialLeave.Create)]
    public async Task<IActionResult> UploadSpecialLeaveAttachment(int leaveId,
        [FromForm] UploadLeaveAttachmentDto dto,
        CancellationToken cancellationToken)
    {
        var result = await _service.UploadEmployeeSpecialLeaveAsync(
            leaveId,
            dto,
            cancellationToken);


        if (!result.Success)
            return BadRequest(result);


        return Ok(result);
    }



    [HttpGet("employee-leave/{leaveId:int}")]
    [Authorize(Policy = HRPermissions.EmployeeLeave.View)]
    public async Task<IActionResult> GetByEmployeeLeave(
        int leaveId,
        CancellationToken cancellationToken)
    {
        var result = await _service.GetByLeaveAsync(
            leaveId,
            LeaveCategory.Regular,
            cancellationToken);

        if (!result.Success)
            return BadRequest(result);

        return Ok(result);
    }

    [HttpGet("special-leave/{leaveId:int}")]
    [Authorize(Policy = HRPermissions.EmployeeSpecialLeave.View)]
    public async Task<IActionResult> GetBySpecialLeave(
        int leaveId,
        CancellationToken cancellationToken)
    {
        var result = await _service.GetByLeaveAsync(
            leaveId,
            LeaveCategory.Special,
            cancellationToken);

        if (!result.Success)
            return BadRequest(result);

        return Ok(result);
    }

    [HttpGet("{attachmentId:int}/download")]
    [Authorize(Policy = HRPermissions.EmployeeLeave.View)]
    public async Task<IActionResult> Download(
        int attachmentId,
        CancellationToken cancellationToken)
    {
        var attachment = await _service.GetAttachmentForDeleteAsync(attachmentId, cancellationToken);
        if (attachment == null)
            return NotFound();

        if (attachment.EmployeeSpecialLeaveId != null)
            return Forbid();

        var result = await _service.DownloadAsync(
            attachmentId,
            cancellationToken);

        if (!result.Success)
            return NotFound(result);

        var fileStream = result.Data;
        return File(fileStream.Stream, fileStream.ContentType, fileStream.FileName);
    }

    [HttpGet("special-leave/{attachmentId:int}/download")]
    [Authorize(Policy = HRPermissions.EmployeeSpecialLeave.View)]
    public async Task<IActionResult> DownloadSpecialLeave(
        int attachmentId,
        CancellationToken cancellationToken)
    {
        var attachment = await _service.GetAttachmentForDeleteAsync(attachmentId, cancellationToken);
        if (attachment == null)
            return NotFound();

        if (attachment.EmployeeLeaveId != null)
            return Forbid();

        var result = await _service.DownloadAsync(
            attachmentId,
            cancellationToken);

        if (!result.Success)
            return NotFound(result);

        var fileStream = result.Data;
        return File(fileStream.Stream, fileStream.ContentType, fileStream.FileName);
    }


    [HttpDelete("employee-leave/{id:int}")]
    [Authorize(Policy = HRPermissions.EmployeeLeave.Delete)]
    public async Task<IActionResult> DeleteEmployeeLeave(int id,
        CancellationToken cancellationToken)
    {
        var attachment = await _service.GetAttachmentForDeleteAsync(id, cancellationToken);
        if (attachment == null)
            return NotFound();

        if (attachment.EmployeeSpecialLeaveId != null)
            return Forbid();

        var result = await _service.DeleteAsync(
            id,
            cancellationToken);


        if (!result.Success)
            return BadRequest(result);


        return Ok(result);
    }

    [HttpDelete("special-leave/{id:int}")]
    [Authorize(Policy = HRPermissions.EmployeeSpecialLeave.Cancel)]
    public async Task<IActionResult> DeleteSpecialLeave(int id,
        CancellationToken cancellationToken)
    {
        var attachment = await _service.GetAttachmentForDeleteAsync(id, cancellationToken);
        if (attachment == null)
            return NotFound();

        if (attachment.EmployeeLeaveId != null)
            return Forbid();

        var result = await _service.DeleteAsync(
            id,
            cancellationToken);


        if (!result.Success)
            return BadRequest(result);


        return Ok(result);
    }
}