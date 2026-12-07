using FluentValidation;
using MicroERP.Application.Common.DTOs;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.Interfaces;
using MicroERP.Application.Features.EmployeeAttendance.AttendanceLogs.Calculators;
using MicroERP.Domin.Entities.EmployeeAttendance;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.Services;

public class AttendanceService : IAttendanceService
{
    private readonly IApplicationDbContext _context;
    private readonly IAttendanceCalculator _calculator;
    private readonly IAttendanceQueries _queries;
    private readonly IValidator<CreateAttendanceDto> _createValidator;


    public AttendanceService(
        IApplicationDbContext context,
        IAttendanceCalculator calculator,
        IAttendanceQueries queries,
        IValidator<CreateAttendanceDto> createValidator)
    {
        _context = context;
        _calculator = calculator;
        _queries = queries;
        _createValidator = createValidator;
    }



    public async Task<Result<AttendanceDto>> CreateAsync(
        CreateAttendanceDto dto,
        CancellationToken cancellationToken = default)
    {
        var validationResult = await _createValidator.ValidateAsync(
            dto,
            cancellationToken);

        if (!validationResult.IsValid)
        {
            return Result<AttendanceDto>
                .Failure(
                    string.Join(
                        Environment.NewLine,
                        validationResult.Errors.Select(x => x.ErrorMessage)));
        }


        var employee = await _context.Employees
            .Include(x => x.WorkSchedule)
            .FirstOrDefaultAsync(
                x => x.Id == dto.EmployeeId,
                cancellationToken);


        if (employee == null)
        {
            return Result<AttendanceDto>
                .Failure("Employee not found");
        }



        var exists = await _context.AttendanceRecords
            .AnyAsync(
                x => x.EmployeeId == dto.EmployeeId
                && x.Date == dto.Date,
                cancellationToken);



        if (exists)
        {
            return Result<AttendanceDto>
                .Failure("Attendance already exists");
        }


        var usesShiftTimes =
            dto.Status == AttendanceStatus.Present ||
            dto.Status == AttendanceStatus.PartialAttendance;


        if (usesShiftTimes)
        {
            var schedule = employee.WorkSchedule;

            if (schedule == null)
            {
                return Result<AttendanceDto>
                    .Failure("Employee does not have work schedule.");
            }


            var timesValidation =
                dto.Status == AttendanceStatus.Present
                    ? ValidatePresentTimes(dto, schedule)
                    : ValidatePartialTimes(dto, schedule);

            if (timesValidation != null)
            {
                return Result<AttendanceDto>
                    .Failure(timesValidation);
            }
        }



        var attendance = new AttendanceRecord
        {
            EmployeeId = dto.EmployeeId,

            Date = dto.Date,

            Status = dto.Status,

            Notes = dto.Notes
        };


        if (usesShiftTimes)
        {
            AddShiftTimeTransactions(
                attendance,
                dto);
        }



        await using var transaction =
            await _context.Database.BeginTransactionAsync(
                cancellationToken);

        try
        {
            _context.AttendanceRecords.Add(attendance);


            await _context.SaveChangesAsync(
                cancellationToken);


            if (usesShiftTimes)
            {
                var errors = new List<string>();

                await _calculator.CalculateAsync(
                    attendance,
                    errors,
                    cancellationToken);

                await _context.SaveChangesAsync(
                    cancellationToken);
            }



            var created = await _queries.GetByIdAsync(
                attendance.Id,
                cancellationToken);

            if (!created.Success || created.Data == null)
            {
                await transaction.RollbackAsync(
                    cancellationToken);

                return Result<AttendanceDto>
                    .Failure(created.Message);
            }


            await transaction.CommitAsync(
                cancellationToken);


            return Result<AttendanceDto>
                .Succeeded(created.Data);
        }
        catch
        {
            await transaction.RollbackAsync(
                cancellationToken);

            throw;
        }
    }





    public async Task<Result<List<LookupDto>>> GetEmployeeLookupAsync(
        CancellationToken cancellationToken = default)
    {
        var employees = await _context.Employees
            .AsNoTracking()
            .Where(x => x.IsActive)
            .OrderBy(x => x.User.FullName)
            .Select(x => new LookupDto
            {
                Value = x.Id.ToString(),
                Text = x.User.FullName
            })
            .ToListAsync(cancellationToken);

        return Result<List<LookupDto>>
            .Succeeded(employees);
    }



    public async Task<Result<AttendanceScheduleLookupDto?>>
        GetEmployeeScheduleAsync(
            int employeeId,
            CancellationToken cancellationToken = default)
    {
        var employeeExists = await _context.Employees
            .AnyAsync(
                x => x.Id == employeeId,
                cancellationToken);

        if (!employeeExists)
        {
            return Result<AttendanceScheduleLookupDto?>
                .Failure("Employee not found");
        }


        var schedule = await _context.Employees
            .AsNoTracking()
            .Where(x => x.Id == employeeId)
            .Select(x => x.WorkSchedule == null
                ? null
                : new AttendanceScheduleLookupDto
                {
                    WorkScheduleId = x.WorkSchedule.Id,
                    Name = x.WorkSchedule.Name,
                    FirstShiftStart = x.WorkSchedule.FirstShiftStart,
                    FirstShiftEnd = x.WorkSchedule.FirstShiftEnd,
                    SecondShiftStart = x.WorkSchedule.SecondShiftStart,
                    SecondShiftEnd = x.WorkSchedule.SecondShiftEnd
                })
            .FirstOrDefaultAsync(cancellationToken);


        return Result<AttendanceScheduleLookupDto?>
            .Succeeded(schedule);
    }



    public async Task<Result<AttendanceDto>> UpdateAsync(
        int id,
        UpdateAttendanceDto dto,
        CancellationToken cancellationToken = default)
    {
        var attendance =
            await _context.AttendanceRecords
            .FirstOrDefaultAsync(
                x => x.Id == id,
                cancellationToken);



        if (attendance == null)
        {
            return Result<AttendanceDto>
                .Failure("Attendance not found");
        }



        if (!string.IsNullOrWhiteSpace(dto.Notes))
        {
            attendance.Notes = dto.Notes;
        }



        if (dto.Status.HasValue)
        {
            attendance.Status = dto.Status.Value;
        }



        await _context.SaveChangesAsync(
            cancellationToken);



        return Result<AttendanceDto>
            .Succeeded(
                MapToDto(attendance));
    }





    public async Task<Result<bool>> DeleteAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        var attendance =
            await _context.AttendanceRecords
            .FirstOrDefaultAsync(
                x => x.Id == id,
                cancellationToken);



        if (attendance == null)
        {
            return Result<bool>
                .Failure("Attendance not found");
        }



        attendance.IsDeleted = true;



        await _context.SaveChangesAsync(
            cancellationToken);



        return Result<bool>
            .Succeeded(true);
    }




    private static string? ValidatePresentTimes(
        CreateAttendanceDto dto,
        WorkSchedule schedule)
    {
        if (!dto.FirstShiftCheckIn.HasValue ||
            !dto.FirstShiftCheckOut.HasValue)
        {
            return "Check-in and check-out are required for both shifts.";
        }


        var firstShiftValidation =
            ValidateShiftTimes(
                dto.FirstShiftCheckIn.Value,
                dto.FirstShiftCheckOut.Value,
                schedule.FirstShiftStart);

        if (firstShiftValidation != null)
        {
            return firstShiftValidation;
        }


        if (schedule.SecondShiftStart.HasValue &&
            schedule.SecondShiftEnd.HasValue)
        {
            if (!dto.SecondShiftCheckIn.HasValue ||
                !dto.SecondShiftCheckOut.HasValue)
            {
                return "Check-in and check-out are required for both shifts.";
            }


            var secondShiftValidation =
                ValidateShiftTimes(
                    dto.SecondShiftCheckIn.Value,
                    dto.SecondShiftCheckOut.Value,
                    schedule.SecondShiftStart.Value);

            if (secondShiftValidation != null)
            {
                return secondShiftValidation;
            }

            return null;
        }


        if (dto.SecondShiftCheckIn.HasValue ||
            dto.SecondShiftCheckOut.HasValue)
        {
            return "Work schedule has no secondary shift.";
        }


        return null;
    }




    private static string? ValidatePartialTimes(
        CreateAttendanceDto dto,
        WorkSchedule schedule)
    {
        var hasFirstShift =
            dto.FirstShiftCheckIn.HasValue &&
            dto.FirstShiftCheckOut.HasValue;

        var hasSecondShift =
            dto.SecondShiftCheckIn.HasValue &&
            dto.SecondShiftCheckOut.HasValue;


        if (!hasFirstShift && !hasSecondShift)
        {
            return "Check-in and check-out are required for the selected shift.";
        }


        if (hasFirstShift && hasSecondShift)
        {
            return "Select exactly one shift for partial attendance.";
        }


        if (hasFirstShift)
        {
            return ValidateShiftTimes(
                dto.FirstShiftCheckIn!.Value,
                dto.FirstShiftCheckOut!.Value,
                schedule.FirstShiftStart);
        }


        if (!schedule.SecondShiftStart.HasValue ||
            !schedule.SecondShiftEnd.HasValue)
        {
            return "Work schedule has no secondary shift.";
        }


        return ValidateShiftTimes(
            dto.SecondShiftCheckIn!.Value,
            dto.SecondShiftCheckOut!.Value,
            schedule.SecondShiftStart.Value);
    }




    private static string? ValidateShiftTimes(
        TimeOnly checkIn,
        TimeOnly checkOut,
        TimeOnly shiftStart)
    {
        if (checkIn < shiftStart)
        {
            return "Check-in cannot be before the scheduled shift start.";
        }


        if (checkOut <= checkIn)
        {
            return "Check-out must be after check-in.";
        }


        return null;
    }




    private static void AddShiftTimeTransactions(
        AttendanceRecord attendance,
        CreateAttendanceDto dto)
    {
        if (dto.FirstShiftCheckIn.HasValue &&
            dto.FirstShiftCheckOut.HasValue)
        {
            attendance.Transactions.Add(
                CreateShiftTimeTransaction(
                    attendance,
                    dto.Date,
                    dto.FirstShiftCheckIn.Value,
                    AttendanceTransactionType.CheckIn,
                    ShiftNumber.First));

            attendance.Transactions.Add(
                CreateShiftTimeTransaction(
                    attendance,
                    dto.Date,
                    dto.FirstShiftCheckOut.Value,
                    AttendanceTransactionType.CheckOut,
                    ShiftNumber.First));
        }


        if (dto.SecondShiftCheckIn.HasValue &&
            dto.SecondShiftCheckOut.HasValue)
        {
            attendance.Transactions.Add(
                CreateShiftTimeTransaction(
                    attendance,
                    dto.Date,
                    dto.SecondShiftCheckIn.Value,
                    AttendanceTransactionType.CheckIn,
                    ShiftNumber.Second));

            attendance.Transactions.Add(
                CreateShiftTimeTransaction(
                    attendance,
                    dto.Date,
                    dto.SecondShiftCheckOut.Value,
                    AttendanceTransactionType.CheckOut,
                    ShiftNumber.Second));
        }
    }




    private static AttendanceTransaction CreateShiftTimeTransaction(
        AttendanceRecord attendance,
        DateOnly date,
        TimeOnly time,
        AttendanceTransactionType type,
        ShiftNumber shiftNumber)
    {
        return new AttendanceTransaction
        {
            AttendanceRecord = attendance,

            TransactionTime = date.ToDateTime(time),

            Type = type,

            ShiftNumber = shiftNumber
        };
    }




    private static AttendanceDto MapToDto(
        AttendanceRecord attendance)
    {
        return new AttendanceDto
        {
            Id = attendance.Id,

            EmployeeId = attendance.EmployeeId,

            Date = attendance.Date,

            WorkedMinutes =
                attendance.WorkedMinutes,

            LateMinutes =
                attendance.LateMinutes,

            LostTimeMinutes =
                attendance.LostTimeMinutes,

            EarlyLeaveMinutes =
                attendance.EarlyLeaveMinutes,

            Status = attendance.Status,

            Notes = attendance.Notes,

            CreatedOn = attendance.CreatedOn
        };
    }
}