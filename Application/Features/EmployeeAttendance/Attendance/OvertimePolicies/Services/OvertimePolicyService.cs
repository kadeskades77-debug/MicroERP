using FluentValidation;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Mappings;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.OvertimePolicies.DTOs;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.OvertimePolicies.Interfaces;
using MicroERP.Domin.Entities.Policies;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.OvertimePolicies.Services;

public class OvertimePolicyService : IOvertimePolicyService
{
    private readonly IApplicationDbContext _context;
    private readonly IValidator<CreateOvertimePolicyDto> _createValidator;
    private readonly IValidator<UpdateOvertimePolicyDto> _updateValidator;


    public OvertimePolicyService(
        IApplicationDbContext context,
        IValidator<CreateOvertimePolicyDto> createValidator,
        IValidator<UpdateOvertimePolicyDto> updateValidator)
    {
        _context = context;
        _createValidator = createValidator;
        _updateValidator = updateValidator;
    }


    public async Task<Result<List<OvertimePolicyDto>>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        var policies = await _context.OvertimePolicies
            .AsNoTracking()
            .ToListAsync(cancellationToken);


        return Result<List<OvertimePolicyDto>>.Succeeded(
            policies.Select(x => x.ToDto()).ToList());
    }


    public async Task<Result<OvertimePolicyDto>> GetByIdAsync(int id,
        CancellationToken cancellationToken = default)
    {
        var policy = await _context.OvertimePolicies
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.Id == id,
                cancellationToken);


        if (policy == null)
            return Result<OvertimePolicyDto>.Failure(
                "Overtime policy not found.");


        return Result<OvertimePolicyDto>.Succeeded(
            policy.ToDto());
    }


    public async Task<Result<OvertimePolicyDto>> CreateAsync(
        CreateOvertimePolicyDto dto,
        CancellationToken cancellationToken = default)
    {
        var createValidation =
            await _createValidator.ValidateAsync(
                dto,
                cancellationToken);


        if (!createValidation.IsValid)
        {
            return Result<OvertimePolicyDto>.Failure(
                string.Join(
                    Environment.NewLine,
                    createValidation.Errors.Select(x => x.ErrorMessage)));
        }


        // Single-default integrity: the filtered unique index on
        // IsDefault (= 1) allows at most one default row, and every
        // consumer (AttendanceOvertimeService, EmployeeOvertimeService,
        // OvertimeCalculationService) resolves the policy via IsDefault.
        if (dto.IsDefault)
        {
            var otherDefaults = await _context.OvertimePolicies
                .Where(x => x.IsDefault)
                .ToListAsync(cancellationToken);


            foreach (var otherDefault in otherDefaults)
                otherDefault.IsDefault = false;
        }


        var policy = new OvertimePolicy
        {
            Name = dto.Name,

            NormalMultiplier = dto.NormalMultiplier,

            WeekendMultiplier = dto.WeekendMultiplier,

            MinimumWeekendHolidayWorkMinutes =
                dto.MinimumWeekendHolidayWorkMinutes,

            HolidayMultiplier = dto.HolidayMultiplier,

            WorkingHoursPerDay = dto.WorkingHoursPerDay,

            MaxHoursPerDay = dto.MaxHoursPerDay,

            MinimumNormalOvertimeMinutes =
                dto.MinimumNormalOvertimeMinutes,

            RequireApproval = dto.RequireApproval,

            IsDefault = dto.IsDefault
        };


        _context.OvertimePolicies.Add(policy);


        await _context.SaveChangesAsync(cancellationToken);


        return Result<OvertimePolicyDto>.Succeeded(
            policy.ToDto());
    }


    public async Task<Result<OvertimePolicyDto>> UpdateAsync(
        int id,
        UpdateOvertimePolicyDto dto,
        CancellationToken cancellationToken = default)
    {
        var updateValidation =
            await _updateValidator.ValidateAsync(
                dto,
                cancellationToken);


        if (!updateValidation.IsValid)
        {
            return Result<OvertimePolicyDto>.Failure(
                string.Join(
                    Environment.NewLine,
                    updateValidation.Errors.Select(x => x.ErrorMessage)));
        }


        var policy = await _context.OvertimePolicies
            .FirstOrDefaultAsync(
                x => x.Id == id,
                cancellationToken);


        if (policy == null)
            return Result<OvertimePolicyDto>.Failure(
                "Overtime policy not found.");


        // Single-default integrity guards (see CreateAsync above).
        if (dto.IsDefault == false && policy.IsDefault)
        {
            var otherDefaultExists = await _context.OvertimePolicies
                .AnyAsync(
                    x => x.Id != id && x.IsDefault,
                    cancellationToken);


            if (!otherDefaultExists)
            {
                return Result<OvertimePolicyDto>.Failure(
                    "Cannot remove the default flag from the only default overtime policy. Set another policy as default first.");
            }
        }


        if (dto.IsDefault == true)
        {
            var otherDefaults = await _context.OvertimePolicies
                .Where(x => x.Id != id && x.IsDefault)
                .ToListAsync(cancellationToken);


            foreach (var otherDefault in otherDefaults)
                otherDefault.IsDefault = false;


            policy.IsDefault = true;
        }
        else if (dto.IsDefault == false)
        {
            policy.IsDefault = false;
        }


        if (dto.Name != null)
            policy.Name = dto.Name;


        if (dto.NormalMultiplier.HasValue)
            policy.NormalMultiplier = dto.NormalMultiplier.Value;


        if (dto.WeekendMultiplier.HasValue)
            policy.WeekendMultiplier = dto.WeekendMultiplier.Value;


        if (dto.MinimumWeekendHolidayWorkMinutes.HasValue)
            policy.MinimumWeekendHolidayWorkMinutes =
                dto.MinimumWeekendHolidayWorkMinutes.Value;


        if (dto.HolidayMultiplier.HasValue)
            policy.HolidayMultiplier = dto.HolidayMultiplier.Value;


        if (dto.WorkingHoursPerDay.HasValue)
            policy.WorkingHoursPerDay = dto.WorkingHoursPerDay.Value;


        if (dto.MaxHoursPerDay.HasValue)
            policy.MaxHoursPerDay = dto.MaxHoursPerDay.Value;


        if (dto.MinimumNormalOvertimeMinutes.HasValue)
            policy.MinimumNormalOvertimeMinutes =
                dto.MinimumNormalOvertimeMinutes.Value;


        if (dto.RequireApproval.HasValue)
            policy.RequireApproval = dto.RequireApproval.Value;


        if (dto.IsActive.HasValue)
            policy.IsActive = dto.IsActive.Value;


        await _context.SaveChangesAsync(cancellationToken);


        return Result<OvertimePolicyDto>.Succeeded(
            policy.ToDto());
    }


    public async Task<Result> DeleteAsync(int id,
        CancellationToken cancellationToken = default)
    {
        var policy = await _context.OvertimePolicies
            .FirstOrDefaultAsync(
                x => x.Id == id,
                cancellationToken);


        if (policy == null)
            return Result.Failure(
                "Overtime policy not found.");


        // Consumers (AttendanceOvertimeService, EmployeeOvertimeService,
        // OvertimeCalculationService) resolve the policy via IsDefault and
        // throw/fail when no default row exists - never delete it.
        if (policy.IsDefault)
            return Result.Failure(
                "The default overtime policy cannot be deleted. Set another policy as default first.");


        _context.OvertimePolicies.Remove(policy);


        await _context.SaveChangesAsync(cancellationToken);


        return Result.Succeeded();
    }
}
