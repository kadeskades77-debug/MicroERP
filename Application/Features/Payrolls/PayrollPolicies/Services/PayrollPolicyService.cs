using FluentValidation;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Mappings;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Payrolls.PayrollPolicies.DTOs;
using MicroERP.Application.Features.Payrolls.PayrollPolicies.Interfaces;
using MicroERP.Domin.Entities.Policies;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.Payrolls.PayrollPolicies.Services;

public class PayrollPolicyService : IPayrollPolicyService
{
    private readonly IApplicationDbContext _context;
    private readonly IValidator<CreatePayrollPolicyDto> _createValidator;
    private readonly IValidator<UpdatePayrollPolicyDto> _updateValidator;


    public PayrollPolicyService(
        IApplicationDbContext context,
        IValidator<CreatePayrollPolicyDto> createValidator,
        IValidator<UpdatePayrollPolicyDto> updateValidator)
    {
        _context = context;
        _createValidator = createValidator;
        _updateValidator = updateValidator;
    }



    public async Task<Result<List<PayrollPolicyDto>>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        var policies = await _context.PayrollPolicys
            .AsNoTracking()
            .ToListAsync(cancellationToken);


        return Result<List<PayrollPolicyDto>>.Succeeded(
            policies.Select(x => x.ToDto()).ToList());
    }



    public async Task<Result<PayrollPolicyDto>> GetByIdAsync(int id,
        CancellationToken cancellationToken = default)
    {
        var policy = await _context.PayrollPolicys
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.Id == id,
                cancellationToken);


        if (policy == null)
            return Result<PayrollPolicyDto>.Failure(
                "Payroll policy not found.");


        return Result<PayrollPolicyDto>.Succeeded(
            policy.ToDto());
    }



    public async Task<Result<PayrollPolicyDto>> CreateAsync(CreatePayrollPolicyDto dto,
        CancellationToken cancellationToken = default)
    {
        var createValidation =
            await _createValidator.ValidateAsync(
                dto,
                cancellationToken);


        if (!createValidation.IsValid)
        {
            return Result<PayrollPolicyDto>.Failure(
                string.Join(
                    Environment.NewLine,
                    createValidation.Errors.Select(x => x.ErrorMessage)));
        }


        // Single-default integrity: the filtered unique index on
        // IsDefault allows at most one default row, and
        // AttendancePayrollCalculator/Overtime services assume one exists.
        if (dto.IsDefault)
        {
            var otherDefaults = await _context.PayrollPolicys
                .Where(x => x.IsDefault)
                .ToListAsync(cancellationToken);


            foreach (var other in otherDefaults)
                other.IsDefault = false;
        }


        var policy = new PayrollPolicy
        {
            Name = dto.Name,

            WorkingDays = dto.WorkingDays,

            WorkingMinutesPerDay = dto.WorkingMinutesPerDay,

            MonthlyFreeMinutes = dto.MonthlyFreeMinutes,

            AbsentDeductionFactor = dto.AbsentDeductionFactor,

            EnablePartialAttendanceDeduction = dto.EnablePartialAttendanceDeduction,

            PartialAttendanceCalculationType = dto.PartialAttendanceCalculationType,

            PartialAttendanceWithPermissionPercentage = dto.PartialAttendanceWithPermissionPercentage,

            PartialAttendanceWithoutPermissionPercentage = dto.PartialAttendanceWithoutPermissionPercentage,

            PartialAttendanceWithPermissionDeductionFactor = dto.PartialAttendanceWithPermissionDeductionFactor,

            PartialAttendanceWithoutPermissionDeductionFactor = dto.PartialAttendanceWithoutPermissionDeductionFactor,

            IsDefault = dto.IsDefault
        };


        _context.PayrollPolicys.Add(policy);


        await _context.SaveChangesAsync(cancellationToken);


        return Result<PayrollPolicyDto>.Succeeded(
            policy.ToDto());
    }



    public async Task<Result<PayrollPolicyDto>> UpdateAsync(int id, UpdatePayrollPolicyDto dto,
        CancellationToken cancellationToken = default)
    {
        var updateValidation =
            await _updateValidator.ValidateAsync(
                dto,
                cancellationToken);


        if (!updateValidation.IsValid)
        {
            return Result<PayrollPolicyDto>.Failure(
                string.Join(
                    Environment.NewLine,
                    updateValidation.Errors.Select(x => x.ErrorMessage)));
        }


        var policy = await _context.PayrollPolicys
            .FirstOrDefaultAsync(
                x => x.Id == id,
                cancellationToken);


        if (policy == null)
            return Result<PayrollPolicyDto>.Failure(
                "Payroll policy not found.");


        // Single-default integrity: clearing IsDefault on the only
        // default policy would leave consumers
        // (AttendancePayrollCalculator) without a default row.
        if (dto.IsDefault == false && policy.IsDefault)
        {
            var otherDefaultExists = await _context.PayrollPolicys
                .AnyAsync(
                    x => x.Id != id && x.IsDefault,
                    cancellationToken);


            if (!otherDefaultExists)
            {
                return Result<PayrollPolicyDto>.Failure(
                    "Cannot remove the default flag from the only default policy. Promote another payroll policy to default first.");
            }
        }


        // Single-default integrity: promote this row and clear IsDefault
        // on every other row so the filtered unique index holds.
        if (dto.IsDefault == true && !policy.IsDefault)
        {
            var otherDefaults = await _context.PayrollPolicys
                .Where(x => x.Id != id && x.IsDefault)
                .ToListAsync(cancellationToken);


            foreach (var other in otherDefaults)
                other.IsDefault = false;
        }


        if (dto.Name != null)
            policy.Name = dto.Name;


        if (dto.WorkingDays.HasValue)
            policy.WorkingDays = dto.WorkingDays.Value;


        if (dto.WorkingMinutesPerDay.HasValue)
            policy.WorkingMinutesPerDay = dto.WorkingMinutesPerDay.Value;


        if (dto.MonthlyFreeMinutes.HasValue)
            policy.MonthlyFreeMinutes = dto.MonthlyFreeMinutes.Value;


        if (dto.AbsentDeductionFactor.HasValue)
            policy.AbsentDeductionFactor = dto.AbsentDeductionFactor.Value;


        if (dto.EnablePartialAttendanceDeduction.HasValue)
            policy.EnablePartialAttendanceDeduction = dto.EnablePartialAttendanceDeduction.Value;


        if (dto.PartialAttendanceCalculationType.HasValue)
            policy.PartialAttendanceCalculationType = dto.PartialAttendanceCalculationType.Value;


        if (dto.PartialAttendanceWithPermissionPercentage.HasValue)
            policy.PartialAttendanceWithPermissionPercentage = dto.PartialAttendanceWithPermissionPercentage.Value;


        if (dto.PartialAttendanceWithoutPermissionPercentage.HasValue)
            policy.PartialAttendanceWithoutPermissionPercentage = dto.PartialAttendanceWithoutPermissionPercentage.Value;


        if (dto.PartialAttendanceWithPermissionDeductionFactor.HasValue)
            policy.PartialAttendanceWithPermissionDeductionFactor = dto.PartialAttendanceWithPermissionDeductionFactor.Value;


        if (dto.PartialAttendanceWithoutPermissionDeductionFactor.HasValue)
            policy.PartialAttendanceWithoutPermissionDeductionFactor = dto.PartialAttendanceWithoutPermissionDeductionFactor.Value;


        if (dto.IsDefault.HasValue)
            policy.IsDefault = dto.IsDefault.Value;


        if (dto.IsActive.HasValue)
            policy.IsActive = dto.IsActive.Value;


        await _context.SaveChangesAsync(cancellationToken);


        return Result<PayrollPolicyDto>.Succeeded(
            policy.ToDto());
    }



    public async Task<Result> DeleteAsync(int id,
        CancellationToken cancellationToken = default)
    {
        var policy = await _context.PayrollPolicys
            .FirstOrDefaultAsync(
                x => x.Id == id,
                cancellationToken);


        if (policy == null)
            return Result.Failure(
                "Payroll policy not found.");


        // AttendancePayrollCalculator uses FirstAsync(x => x.IsDefault)
        // and Overtime services throw when no default exists, so the
        // default policy can never be deleted.
        if (policy.IsDefault)
            return Result.Failure(
                "Cannot delete the default payroll policy. Promote another payroll policy to default first.");


        _context.PayrollPolicys.Remove(policy);


        await _context.SaveChangesAsync(cancellationToken);


        return Result.Succeeded();
    }
}
