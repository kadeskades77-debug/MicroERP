
using AutoMapper;
using AutoMapper.QueryableExtensions;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Payrolls.EmployeeLoans.DTOs;
using MicroERP.Application.Features.Payrolls.EmployeeLoans.Interfaces;
using Microsoft.EntityFrameworkCore;


namespace MicroERP.Application.Features.Payrolls.EmployeeLoans.Services;

public class EmployeeLoanInstallmentService : IEmployeeLoanInstallmentService
{
    private readonly IApplicationDbContext _context;
    private readonly IMapper _mapper;

    public EmployeeLoanInstallmentService(
        IApplicationDbContext context,
        IMapper mapper)
    {
        _context = context;
        _mapper = mapper;
    }

    public async Task<Result<IReadOnlyList<EmployeeLoanInstallmentDto>>> GetByLoanIdAsync(
        int loanId,
        CancellationToken cancellationToken = default)
    {
        var data = await _context.EmployeeLoanInstallments
            .Where(x => x.EmployeeLoanId == loanId)
            .OrderBy(x => x.DueDate)
            .ThenBy(x => x.InstallmentNumber)
            .ProjectTo<EmployeeLoanInstallmentDto>(
                _mapper.ConfigurationProvider)
            .ToListAsync(cancellationToken);

        return Result<IReadOnlyList<EmployeeLoanInstallmentDto>>
            .Succeeded(data);
    }

    public async Task<Result<EmployeeLoanInstallmentDto>> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        var data = await _context.EmployeeLoanInstallments
            .Where(x => x.Id == id)
            .ProjectTo<EmployeeLoanInstallmentDto>(
                _mapper.ConfigurationProvider)
            .FirstOrDefaultAsync(cancellationToken);

        if (data == null)
        {
            return Result<EmployeeLoanInstallmentDto>
                .Failure("Loan installment not found.");
        }

        return Result<EmployeeLoanInstallmentDto>
            .Succeeded(data);
    }
}
