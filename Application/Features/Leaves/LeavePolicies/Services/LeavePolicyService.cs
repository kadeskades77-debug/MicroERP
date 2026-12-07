using FluentValidation;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Mappings;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Leaves.EmployeeLeaveBalances.DTOs;
using MicroERP.Application.Features.Leaves.LeavePolicies.DTOs;
using MicroERP.Application.Features.Leaves.LeavePolicies.Interfaces;
using MicroERP.Domin.Entities.Policies;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.Leaves.LeavePolicies.Services;

public class LeavePolicyService : ILeavePolicyService
{
    private readonly IApplicationDbContext _context;
    private readonly IValidator<CreateLeavePolicyDto> _createValidator;
    private readonly IValidator<UpdateLeavePolicyDto> _updateValidator;


    public LeavePolicyService(
        IApplicationDbContext context,
        IValidator<CreateLeavePolicyDto> createValidator,
        IValidator<UpdateLeavePolicyDto> updateValidator)
    {
        _context = context;
        _createValidator = createValidator;
        _updateValidator = updateValidator;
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



    // Q15: typed read for balance generation. Filters IsActive explicitly;
    // the global IsDeleted == 0 query filter (ApplicationDbContext) applies
    // on top. GetAllAsync above is intentionally unchanged.
    public async Task<Result<List<LeavePolicyDto>>> GetActiveForGenerationAsync(
        CancellationToken cancellationToken = default)
    {
        var policies = await _context.LeavePolicies
            .AsNoTracking()
            .Where(x => x.IsActive)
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
        var createValidation =
            await _createValidator.ValidateAsync(
                dto,
                cancellationToken);


        if (!createValidation.IsValid)
        {
            return Result<LeavePolicyDto>.Failure(
                string.Join(
                    Environment.NewLine,
                    createValidation.Errors.Select(x => x.ErrorMessage)));
        }


        if (dto.LeaveType == LeaveType.Unknown)
            return Result<LeavePolicyDto>.Failure(
                "Leave type is required.");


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

            DaysPerMonth = 0,

            MaximumDaysPerYear =
                dto.LeaveType == LeaveType.Emergency
                    ? dto.MaximumDaysPerYear
                    : 0,

            MaximumDaysPerRequest = dto.MaximumDaysPerRequest,

            AllowNegativeBalance = false,

            MaxNegativeDays = 0,

            RequiresBalance = RequiresBalanceFor(dto.LeaveType)
        };


        if (IsDaysPerMonthType(dto.LeaveType))
        {
            policy.DaysPerMonth = dto.DaysPerMonth;

            policy.MaximumDaysPerYear =
                (int)Math.Round(
                    dto.DaysPerMonth * 12,
                    MidpointRounding.AwayFromZero);
        }


        var effectiveAllowNegativeBalance =
            dto.AllowNegativeBalance;


        var effectiveMaxNegativeDays =
            dto.MaxNegativeDays;


        if (!IsDaysPerMonthType(dto.LeaveType))
        {
            effectiveAllowNegativeBalance = false;
            effectiveMaxNegativeDays = 0;
        }
        else if (!effectiveAllowNegativeBalance)
        {
            effectiveMaxNegativeDays = 0;
        }
        else if (effectiveMaxNegativeDays <= 0)
        {
            return Result<LeavePolicyDto>.Failure(
                "Max negative days must be greater than zero when negative balance is allowed.");
        }


        policy.AllowNegativeBalance =
            effectiveAllowNegativeBalance;


        policy.MaxNegativeDays =
            effectiveMaxNegativeDays;


        _context.LeavePolicies.Add(policy);


        await _context.SaveChangesAsync(cancellationToken);


        return Result<LeavePolicyDto>.Succeeded(
            policy.ToDto());
    }



    public async Task<Result<LeavePolicyDto>> UpdateAsync(int id,UpdateLeavePolicyDto dto,
        CancellationToken cancellationToken = default)
    {
        var updateValidation =
            await _updateValidator.ValidateAsync(
                dto,
                cancellationToken);


        if (!updateValidation.IsValid)
        {
            return Result<LeavePolicyDto>.Failure(
                string.Join(
                    Environment.NewLine,
                    updateValidation.Errors.Select(x => x.ErrorMessage)));
        }


        var policy = await _context.LeavePolicies
            .FirstOrDefaultAsync(
                x => x.Id == id,
                cancellationToken);


        if (policy == null)
            return Result<LeavePolicyDto>.Failure(
                "Leave policy not found.");


        var effectiveDaysPerMonth =
            dto.DaysPerMonth ?? policy.DaysPerMonth;


        var effectiveAllowNegativeBalance =
            dto.AllowNegativeBalance ?? policy.AllowNegativeBalance;


        var effectiveMaxNegativeDays =
            dto.MaxNegativeDays ?? policy.MaxNegativeDays;


        if (!IsDaysPerMonthType(policy.LeaveType))
        {
            effectiveAllowNegativeBalance = false;
            effectiveMaxNegativeDays = 0;
        }
        else if (!effectiveAllowNegativeBalance)
        {
            effectiveMaxNegativeDays = 0;
        }
        else if (effectiveMaxNegativeDays <= 0)
        {
            return Result<LeavePolicyDto>.Failure(
                "Max negative days must be greater than zero when negative balance is allowed.");
        }


        if (IsDaysPerMonthType(policy.LeaveType))
        {
            policy.DaysPerMonth =
                effectiveDaysPerMonth;


            policy.MaximumDaysPerYear =
                (int)Math.Round(
                    effectiveDaysPerMonth * 12,
                    MidpointRounding.AwayFromZero);
        }
        else if (policy.LeaveType == LeaveType.Emergency &&
                 dto.MaximumDaysPerYear.HasValue)
        {
            policy.MaximumDaysPerYear =
                dto.MaximumDaysPerYear.Value;
        }


        if (dto.MaximumDaysPerRequest.HasValue)
            policy.MaximumDaysPerRequest =
                dto.MaximumDaysPerRequest.Value;


        policy.AllowNegativeBalance =
            effectiveAllowNegativeBalance;


        policy.MaxNegativeDays =
            effectiveMaxNegativeDays;


        if (dto.IsActive.HasValue)
            policy.IsActive =
                dto.IsActive.Value;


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


    private static bool IsDaysPerMonthType(
        LeaveType leaveType)
    {
        return leaveType == LeaveType.Annual ||
               leaveType == LeaveType.Sick;
    }


    private static bool RequiresBalanceFor(
        LeaveType leaveType)
    {
        return leaveType == LeaveType.Annual ||
               leaveType == LeaveType.Sick ||
               leaveType == LeaveType.Emergency;
    }
}
