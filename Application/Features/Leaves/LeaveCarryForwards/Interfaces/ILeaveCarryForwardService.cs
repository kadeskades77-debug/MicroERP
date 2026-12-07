using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Leaves.LeaveCarryForwards.DTOs;

namespace MicroERP.Application.Features.Leaves.LeaveCarryForwards.Interfaces;

public interface ILeaveCarryForwardService
{
    Task<Result<List<CarryForwardDto>>> GetAllAsync(
        int? statusId,
        int? sourceYear,
        int? employeeId,
        CancellationToken cancellationToken = default);


    Task<Result<CarryForwardDto>> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default);


    Task<Result<CarryForwardDto>> ApproveAsync(
        int id,
        ApproveCarryForwardDto dto,
        string userId,
        CancellationToken cancellationToken = default);


    Task<Result<List<CarryForwardDto>>> BulkApproveAsync(
        BulkApproveCarryForwardDto dto,
        string userId,
        CancellationToken cancellationToken = default);


    Task<Result<CarryForwardDto>> RejectAsync(
        int id,
        RejectCarryForwardDto dto,
        string userId,
        CancellationToken cancellationToken = default);
}
