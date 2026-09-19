using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Leaves.EmployeeLeaveBalances.DTOs;
using MicroERP.Application.Features.Leaves.LeavePolicies.DTOs;

namespace MicroERP.Application.Features.Leaves.LeavePolicies.Interfaces;

public interface ILeavePolicyService
{
    Task<Result<List<LeavePolicyDto>>> GetAllAsync(
        CancellationToken cancellationToken = default);


    Task<Result<LeavePolicyDto>> GetByIdAsync(int id,
        CancellationToken cancellationToken = default);


    Task<Result<LeavePolicyDto>> CreateAsync(CreateLeavePolicyDto dto,
        CancellationToken cancellationToken = default);


    Task<Result<LeavePolicyDto>> UpdateAsync(int id,UpdateLeavePolicyDto dto,
        CancellationToken cancellationToken = default);


    Task<Result> DeleteAsync(int id,
        CancellationToken cancellationToken = default);
}
