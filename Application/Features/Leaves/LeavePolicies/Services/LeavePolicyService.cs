using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Mappings;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Leaves.EmployeeLeaveBalances.DTOs;
using MicroERP.Application.Features.Leaves.LeavePolicies.DTOs;
using MicroERP.Application.Features.Leaves.LeavePolicies.Interfaces;
using MicroERP.Domin.Entities.Policies;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.Leaves.LeavePolicies.Services;

public class LeavePolicyService : ILeavePolicyService
{
    private readonly IApplicationDbContext _context;


    public LeavePolicyService(
        IApplicationDbContext context)
    {
        _context = context;
    }



    public async Task<Result<List<LeavePolicyDto>>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        var policies = await _context.LeavePolicies
            .AsNoTracking()
            .ToListAsync(cancellationToken);


        return Result<List<LeavePolicyDto>>.Succeeded(
            policies.Select(x => x.ToDto()).ToList());
    }



    public async Task<Result<LeavePolicyDto>> GetByIdAsync(int id,
        CancellationToken cancellationToken = default)
    {
        var policy = await _context.LeavePolicies
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.Id == id,
                cancellationToken);


        if (policy == null)
            return Result<LeavePolicyDto>.Failure(
                "Leave policy not found.");


        return Result<LeavePolicyDto>.Succeeded(
            policy.ToDto());
    }



    public async Task<Result<LeavePolicyDto>> CreateAsync(CreateLeavePolicyDto dto,
        CancellationToken cancellationToken = default)
    {
        var exists = await _context.LeavePolicies
            .AnyAsync(
                x => x.LeaveType == dto.LeaveType,
                cancellationToken);


        if (exists)
            return Result<LeavePolicyDto>.Failure(
                "A leave policy for this leave type already exists.");


        var policy = new LeavePolicy
        {
            LeaveType = dto.LeaveType,

            DaysPerMonth = dto.DaysPerMonth,

            MaximumDaysPerYear = dto.MaximumDaysPerYear,

            AllowNegativeBalance = dto.AllowNegativeBalance,

            MaxNegativeDays = dto.MaxNegativeDays,

            RequiresBalance = dto.RequiresBalance
        };


        _context.LeavePolicies.Add(policy);


        await _context.SaveChangesAsync(cancellationToken);


        return Result<LeavePolicyDto>.Succeeded(
            policy.ToDto());
    }



    public async Task<Result<LeavePolicyDto>> UpdateAsync(int id,UpdateLeavePolicyDto dto,
        CancellationToken cancellationToken = default)
    {
        var policy = await _context.LeavePolicies
            .FirstOrDefaultAsync(
                x => x.Id == id,
                cancellationToken);


        if (policy == null)
            return Result<LeavePolicyDto>.Failure(
                "Leave policy not found.");


        if (dto.DaysPerMonth.HasValue)
            policy.DaysPerMonth = dto.DaysPerMonth.Value;


        if (dto.MaximumDaysPerYear.HasValue)
            policy.MaximumDaysPerYear = dto.MaximumDaysPerYear.Value;


        if (dto.AllowNegativeBalance.HasValue)
            policy.AllowNegativeBalance = dto.AllowNegativeBalance.Value;


        if (dto.MaxNegativeDays.HasValue)
            policy.MaxNegativeDays = dto.MaxNegativeDays.Value;


        if (dto.RequiresBalance.HasValue)
            policy.RequiresBalance = dto.RequiresBalance.Value;


        await _context.SaveChangesAsync(cancellationToken);


        return Result<LeavePolicyDto>.Succeeded(
            policy.ToDto());
    }



    public async Task<Result> DeleteAsync(int id,
        CancellationToken cancellationToken = default)
    {
        var policy = await _context.LeavePolicies
            .FirstOrDefaultAsync(
                x => x.Id == id,
                cancellationToken);


        if (policy == null)
            return Result.Failure(
                "Leave policy not found.");


        _context.LeavePolicies.Remove(policy);


        await _context.SaveChangesAsync(cancellationToken);


        return Result.Succeeded();
    }
}
