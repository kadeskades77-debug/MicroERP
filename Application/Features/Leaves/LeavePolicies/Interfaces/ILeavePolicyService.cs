using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Leaves.EmployeeLeaveBalances.DTOs;
using MicroERP.Application.Features.Leaves.LeavePolicies.DTOs;

namespace MicroERP.Application.Features.Leaves.LeavePolicies.Interfaces;

public interface ILeavePolicyService
{
    Task<Result<List<LeavePolicyDto>>> GetAllAsync(
        CancellationToken cancellationToken = default);


    // Q15: dedicated typed read for balance generation - returns only the
    // active policies the generator needs. GetAllAsync keeps its original
    // contract (unfiltered).
    Task<Result<List<LeavePolicyDto>>> GetActiveForGenerationAsync(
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
