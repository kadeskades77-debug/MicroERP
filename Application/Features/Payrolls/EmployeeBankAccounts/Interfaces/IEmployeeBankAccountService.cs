using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Payrolls.EmployeeBankAccounts.DTOs;

namespace MicroERP.Application.Features.Payrolls.EmployeeBankAccounts.Interfaces;

public interface IEmployeeBankAccountService
{
    Task<Result<List<EmployeeBankAccountDto>>> GetByEmployeeIdAsync(
        int employeeId,
        CancellationToken cancellationToken = default);

    Task<Result<EmployeeBankAccountDto>> GetByIdAsync(
        int employeeId,
        int id,
        CancellationToken cancellationToken = default);

    Task<Result<EmployeeBankAccountDto>> CreateAsync(
        int employeeId,
        CreateEmployeeBankAccountDto dto,
        CancellationToken cancellationToken = default);

    Task<Result<EmployeeBankAccountDto>> UpdateAsync(
        int employeeId,
        int id,
        UpdateEmployeeBankAccountDto dto,
        CancellationToken cancellationToken = default);

    Task<Result> DeleteAsync(
        int employeeId,
        int id,
        CancellationToken cancellationToken = default);

    Task<Result<EmployeeBankAccountDto>> SetPrimaryAsync(
        int employeeId,
        int id,
        CancellationToken cancellationToken = default);

    Task<Result> ActivateAsync(
        int employeeId,
        int id,
        CancellationToken cancellationToken = default);

    Task<Result> DeactivateAsync(
        int employeeId,
        int id,
        CancellationToken cancellationToken = default);

    Task<Result<List<MyBankAccountDto>>> GetMyBankAccountsAsync(
        string userId,
        CancellationToken cancellationToken = default);
}
