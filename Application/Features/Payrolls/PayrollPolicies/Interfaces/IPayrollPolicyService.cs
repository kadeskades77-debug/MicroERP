using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Payrolls.PayrollPolicies.DTOs;

namespace MicroERP.Application.Features.Payrolls.PayrollPolicies.Interfaces;

public interface IPayrollPolicyService
{
    Task<Result<List<PayrollPolicyDto>>> GetAllAsync(
        CancellationToken cancellationToken = default);


    Task<Result<PayrollPolicyDto>> GetByIdAsync(int id,
        CancellationToken cancellationToken = default);


    Task<Result<PayrollPolicyDto>> CreateAsync(CreatePayrollPolicyDto dto,
        CancellationToken cancellationToken = default);


    Task<Result<PayrollPolicyDto>> UpdateAsync(int id, UpdatePayrollPolicyDto dto,
        CancellationToken cancellationToken = default);


    Task<Result> DeleteAsync(int id,
        CancellationToken cancellationToken = default);
}
