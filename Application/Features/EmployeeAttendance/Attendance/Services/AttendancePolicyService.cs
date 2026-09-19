using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.Interfaces;
using MicroERP.Domin.Entities.Policies;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.Services;

public class AttendancePolicyService : IAttendancePolicyService
{
    private readonly IApplicationDbContext _context;


    public AttendancePolicyService(
        IApplicationDbContext context)
    {
        _context = context;
    }



    public async Task<Result<List<AttendancePolicyDto>>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        var policies = await _context.AttendancePolicies
            .AsNoTracking()
            .Select(x => new AttendancePolicyDto
            {
                Id = x.Id,

                Name = x.Name,

                AbsentPenaltyPoints =
                    x.AbsentPenaltyPoints,

                PartialAttendancePenaltyPoints =
                    x.PartialAttendancePenaltyPoints,

                UnpaidLeavePenaltyPoints =
                    x.UnpaidLeavePenaltyPoints,

                MonthlyAnnualLeaveLimit =
                    x.MonthlyAnnualLeaveLimit,

                AnnualLeavePenaltyPoints =
                    x.AnnualLeavePenaltyPoints,

                MonthlySickLeaveLimit =
                    x.MonthlySickLeaveLimit,

                SickLeavePenaltyPoints =
                    x.SickLeavePenaltyPoints,

                MissingCheckInPenaltyPoints =
                    x.MissingCheckInPenaltyPoints,

                MissingCheckOutPenaltyPoints =
                    x.MissingCheckOutPenaltyPoints,

                LateGraceMinutes =
                    x.LateGraceMinutes,

                LateMinutesPerPenaltyPoint =
                    x.LateMinutesPerPenaltyPoint,

                LostTimeGraceMinutes =
                    x.LostTimeGraceMinutes,

                LostMinutesPerPenaltyPoint =
                    x.LostMinutesPerPenaltyPoint,

                MonthlyEarlyLeaveLimit =
                    x.MonthlyEarlyLeaveLimit,

                EarlyLeavePenaltyPoints =
                    x.EarlyLeavePenaltyPoints,

                MinimumWorkMinutes =
                    x.MinimumWorkMinutes,

                MinimumPerformanceScore =
                    x.MinimumPerformanceScore,

                MaximumPerformanceScore =
                    x.MaximumPerformanceScore,

                IsDefault = x.IsDefault
            })
            .ToListAsync(cancellationToken);


        return Result<List<AttendancePolicyDto>>
            .Succeeded(policies);
    }


    public async Task<Result<AttendancePolicyDto>> GetByIdAsync(int id,
        CancellationToken cancellationToken = default)
    {
        var policy = await _context.AttendancePolicies
            .AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new AttendancePolicyDto
            {
                Id = x.Id,

                Name = x.Name,

                AbsentPenaltyPoints =
                    x.AbsentPenaltyPoints,

                PartialAttendancePenaltyPoints =
                    x.PartialAttendancePenaltyPoints,

                UnpaidLeavePenaltyPoints =
                    x.UnpaidLeavePenaltyPoints,

                MonthlyAnnualLeaveLimit =
                    x.MonthlyAnnualLeaveLimit,

                AnnualLeavePenaltyPoints =
                    x.AnnualLeavePenaltyPoints,

                MonthlySickLeaveLimit =
                    x.MonthlySickLeaveLimit,

                SickLeavePenaltyPoints =
                    x.SickLeavePenaltyPoints,

                MissingCheckInPenaltyPoints =
                    x.MissingCheckInPenaltyPoints,

                MissingCheckOutPenaltyPoints =
                    x.MissingCheckOutPenaltyPoints,

                LateGraceMinutes =
                    x.LateGraceMinutes,

                LateMinutesPerPenaltyPoint =
                    x.LateMinutesPerPenaltyPoint,

                LostTimeGraceMinutes =
                    x.LostTimeGraceMinutes,

                LostMinutesPerPenaltyPoint =
                    x.LostMinutesPerPenaltyPoint,

                MonthlyEarlyLeaveLimit =
                    x.MonthlyEarlyLeaveLimit,

                EarlyLeavePenaltyPoints =
                    x.EarlyLeavePenaltyPoints,

                MinimumWorkMinutes =
                    x.MinimumWorkMinutes,

                MinimumPerformanceScore =
                    x.MinimumPerformanceScore,

                MaximumPerformanceScore =
                    x.MaximumPerformanceScore,

                IsDefault = x.IsDefault
            })
            .FirstOrDefaultAsync(cancellationToken);



        if (policy == null)
            return Result<AttendancePolicyDto>
                .Failure("Attendance policy not found");


        return Result<AttendancePolicyDto>
            .Succeeded(policy);
    }



    public async Task<Result<AttendancePolicyDto>> CreateAsync(
        CreateAttendancePolicyDto dto,
        CancellationToken cancellationToken = default)
    {
        if (dto.IsDefault)
        {
            var currentDefault =
                await _context.AttendancePolicies
                .Where(x => x.IsDefault)
                .ToListAsync(cancellationToken);


            foreach (var item in currentDefault)
            {
                item.IsDefault = false;
            }
        }



        var policy = new AttendancePolicy
        {
            Name = dto.Name,

            AbsentPenaltyPoints =
                dto.AbsentPenaltyPoints,

            PartialAttendancePenaltyPoints =
                dto.PartialAttendancePenaltyPoints,

            UnpaidLeavePenaltyPoints =
                dto.UnpaidLeavePenaltyPoints,

            MonthlyAnnualLeaveLimit =
                dto.MonthlyAnnualLeaveLimit,

            AnnualLeavePenaltyPoints =
                dto.AnnualLeavePenaltyPoints,

            MonthlySickLeaveLimit =
                dto.MonthlySickLeaveLimit,

            SickLeavePenaltyPoints =
                dto.SickLeavePenaltyPoints,

            MissingCheckInPenaltyPoints =
                dto.MissingCheckInPenaltyPoints,

            MissingCheckOutPenaltyPoints =
                dto.MissingCheckOutPenaltyPoints,

            LateGraceMinutes =
                dto.LateGraceMinutes,

            LateMinutesPerPenaltyPoint =
                dto.LateMinutesPerPenaltyPoint,

            LostTimeGraceMinutes =
                dto.LostTimeGraceMinutes,

            LostMinutesPerPenaltyPoint =
                dto.LostMinutesPerPenaltyPoint,

            MonthlyEarlyLeaveLimit =
                dto.MonthlyEarlyLeaveLimit,

            EarlyLeavePenaltyPoints =
                dto.EarlyLeavePenaltyPoints,

            MinimumWorkMinutes =
                dto.MinimumWorkMinutes,

            MinimumPerformanceScore =
                dto.MinimumPerformanceScore,

            MaximumPerformanceScore =
                dto.MaximumPerformanceScore,

            IsDefault =
                dto.IsDefault
        };


        _context.AttendancePolicies.Add(policy);


        await _context.SaveChangesAsync(
            cancellationToken);


        return Result<AttendancePolicyDto>
            .Succeeded(Map(policy));
    }



    public async Task<Result<AttendancePolicyDto>> UpdateAsync(int id,
      UpdateAttendancePolicyDto dto,
      CancellationToken cancellationToken = default)
    {
        var policy =
            await _context.AttendancePolicies
            .FirstOrDefaultAsync(
                x => x.Id == id,
                cancellationToken);



        if (policy == null)
        {
            return Result<AttendancePolicyDto>
                .Failure("Attendance policy not found");
        }



        if (!string.IsNullOrWhiteSpace(dto.Name))
            policy.Name = dto.Name;


        if (dto.AbsentPenaltyPoints.HasValue)
            policy.AbsentPenaltyPoints =
                dto.AbsentPenaltyPoints.Value;


        if (dto.PartialAttendancePenaltyPoints.HasValue)
            policy.PartialAttendancePenaltyPoints =
                dto.PartialAttendancePenaltyPoints.Value;


        if (dto.UnpaidLeavePenaltyPoints.HasValue)
            policy.UnpaidLeavePenaltyPoints =
                dto.UnpaidLeavePenaltyPoints.Value;


        if (dto.MonthlyAnnualLeaveLimit.HasValue)
            policy.MonthlyAnnualLeaveLimit =
                dto.MonthlyAnnualLeaveLimit.Value;


        if (dto.AnnualLeavePenaltyPoints.HasValue)
            policy.AnnualLeavePenaltyPoints =
                dto.AnnualLeavePenaltyPoints.Value;


        if (dto.MonthlySickLeaveLimit.HasValue)
            policy.MonthlySickLeaveLimit =
                dto.MonthlySickLeaveLimit.Value;


        if (dto.SickLeavePenaltyPoints.HasValue)
            policy.SickLeavePenaltyPoints =
                dto.SickLeavePenaltyPoints.Value;


        if (dto.MissingCheckInPenaltyPoints.HasValue)
            policy.MissingCheckInPenaltyPoints =
                dto.MissingCheckInPenaltyPoints.Value;


        if (dto.MissingCheckOutPenaltyPoints.HasValue)
            policy.MissingCheckOutPenaltyPoints =
                dto.MissingCheckOutPenaltyPoints.Value;


        if (dto.LateGraceMinutes.HasValue)
            policy.LateGraceMinutes =
                dto.LateGraceMinutes.Value;


        if (dto.LateMinutesPerPenaltyPoint.HasValue)
            policy.LateMinutesPerPenaltyPoint =
                dto.LateMinutesPerPenaltyPoint.Value;


        if (dto.LostTimeGraceMinutes.HasValue)
            policy.LostTimeGraceMinutes =
                dto.LostTimeGraceMinutes.Value;


        if (dto.LostMinutesPerPenaltyPoint.HasValue)
            policy.LostMinutesPerPenaltyPoint =
                dto.LostMinutesPerPenaltyPoint.Value;


        if (dto.MonthlyEarlyLeaveLimit.HasValue)
            policy.MonthlyEarlyLeaveLimit =
                dto.MonthlyEarlyLeaveLimit.Value;


        if (dto.EarlyLeavePenaltyPoints.HasValue)
            policy.EarlyLeavePenaltyPoints =
                dto.EarlyLeavePenaltyPoints.Value;


        if (dto.MinimumWorkMinutes.HasValue)
            policy.MinimumWorkMinutes =
                dto.MinimumWorkMinutes.Value;


        if (dto.MinimumPerformanceScore.HasValue)
            policy.MinimumPerformanceScore =
                dto.MinimumPerformanceScore.Value;


        if (dto.MaximumPerformanceScore.HasValue)
            policy.MaximumPerformanceScore =
                dto.MaximumPerformanceScore.Value;


        // تغيير السياسة الافتراضية
        if (dto.IsDefault.HasValue)
        {
            if (dto.IsDefault.Value)
            {
                var oldDefault =
                    await _context.AttendancePolicies
                    .Where(x =>
                        x.IsDefault &&
                        x.Id != policy.Id)
                    .FirstOrDefaultAsync(cancellationToken);


                if (oldDefault != null)
                {
                    oldDefault.IsDefault = false;
                }


                policy.IsDefault = true;
            }
            else
            {
                policy.IsDefault = false;
            }
        }



        await _context.SaveChangesAsync(
            cancellationToken);



        return Result<AttendancePolicyDto>
            .Succeeded(Map(policy));
    }



    public async Task<Result<bool>> DeleteAsync(int id,
        CancellationToken cancellationToken = default)
    {
        var policy =
            await _context.AttendancePolicies
            .FirstOrDefaultAsync(
                x => x.Id == id,
                cancellationToken);



        if (policy == null)
            return Result<bool>
                .Failure("Attendance policy not found");



        if (policy.IsDefault)
        {
            return Result<bool>
                .Failure(
                "Cannot delete default attendance policy");
        }



        policy.IsDeleted = true;


        await _context.SaveChangesAsync(
            cancellationToken);


        return Result<bool>
            .Succeeded(true);
    }


    private static AttendancePolicyDto Map(
     AttendancePolicy policy)
    {
        return new AttendancePolicyDto
        {
            Id = policy.Id,

            Name = policy.Name,

            AbsentPenaltyPoints =
                policy.AbsentPenaltyPoints,

            PartialAttendancePenaltyPoints =
                policy.PartialAttendancePenaltyPoints,

            UnpaidLeavePenaltyPoints =
                policy.UnpaidLeavePenaltyPoints,

            MonthlyAnnualLeaveLimit =
                policy.MonthlyAnnualLeaveLimit,

            AnnualLeavePenaltyPoints =
                policy.AnnualLeavePenaltyPoints,

            MonthlySickLeaveLimit =
                policy.MonthlySickLeaveLimit,

            SickLeavePenaltyPoints =
                policy.SickLeavePenaltyPoints,

            MissingCheckInPenaltyPoints =
                policy.MissingCheckInPenaltyPoints,

            MissingCheckOutPenaltyPoints =
                policy.MissingCheckOutPenaltyPoints,

            LateGraceMinutes =
                policy.LateGraceMinutes,

            LateMinutesPerPenaltyPoint =
                policy.LateMinutesPerPenaltyPoint,

            LostTimeGraceMinutes =
                policy.LostTimeGraceMinutes,

            LostMinutesPerPenaltyPoint =
                policy.LostMinutesPerPenaltyPoint,

            MonthlyEarlyLeaveLimit =
                policy.MonthlyEarlyLeaveLimit,

            EarlyLeavePenaltyPoints =
                policy.EarlyLeavePenaltyPoints,

            MinimumWorkMinutes =
                policy.MinimumWorkMinutes,

            MinimumPerformanceScore =
                policy.MinimumPerformanceScore,

            MaximumPerformanceScore =
                policy.MaximumPerformanceScore,

            IsDefault =
                policy.IsDefault
        };
    }
}
