using AutoMapper;
using AutoMapper.QueryableExtensions;
using FluentValidation;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.Interfaces;
using MicroERP.Application.Features.EmployeeAttendance.AttendanceLogs.Calculators;
using MicroERP.Domin.Entities.EmployeeAttendance;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.Services;

public class AttendanceCorrectionService
    : IAttendanceCorrectionService
{
    private readonly IApplicationDbContext _context;
    private readonly IAttendanceCalculator _calculator;
    private readonly IMapper _mapper;
    private readonly IAuditService _auditService;
    private readonly ICurrentUserService _currentUser;
    private readonly IValidator<CreateAttendanceCorrectionDto> _createValidator;
    private readonly IValidator<RejectAttendanceCorrectionDto> _rejectValidator;


    public AttendanceCorrectionService(
        IApplicationDbContext context,
        IAttendanceCalculator calculator,
        IMapper mapper,
        IAuditService auditService,
        ICurrentUserService currentUser,
        IValidator<CreateAttendanceCorrectionDto> createValidator,
        IValidator<RejectAttendanceCorrectionDto> rejectValidator)
    {
        _context = context;
        _calculator = calculator;
        _mapper = mapper;
        _auditService = auditService;
        _currentUser = currentUser;
        _createValidator = createValidator;
        _rejectValidator = rejectValidator;
    }



    public async Task<Result<AttendanceCorrectionDto>> CreateAsync(
        CreateAttendanceCorrectionDto dto,
        CancellationToken cancellationToken = default)
    {
        var userId = _currentUser.UserId;

        if (string.IsNullOrWhiteSpace(userId))
        {
            return Result<AttendanceCorrectionDto>
                .Failure("User not authenticated.");
        }

        var validationResult = await _createValidator.ValidateAsync(
            dto,
            cancellationToken);

        if (!validationResult.IsValid)
        {
            return Result<AttendanceCorrectionDto>
                .Failure(
                    string.Join(
                        Environment.NewLine,
                        validationResult.Errors.Select(x => x.ErrorMessage)));
        }

        var attendance =
            await _context.AttendanceRecords
            .Include(x => x.Employee)
            .ThenInclude(x => x.User)
            .Include(x => x.Employee)
            .ThenInclude(x => x.WorkSchedule)
            .FirstOrDefaultAsync(
                x => x.Id == dto.AttendanceRecordId,
                cancellationToken);



        if (attendance == null)
        {
            return Result<AttendanceCorrectionDto>
                .Failure("Attendance record not found");
        }



        if (attendance.Employee == null)
        {
            return Result<AttendanceCorrectionDto>
                .Failure(
                    "Employee not found for the attendance record");
        }



        var hasPendingCorrection =
            await _context.AttendanceCorrections
            .AnyAsync(
                x =>
                    x.AttendanceRecordId == attendance.Id &&
                    x.Status == AttendanceCorrectionStatus.Pending,
                cancellationToken);

        if (hasPendingCorrection)
        {
            return Result<AttendanceCorrectionDto>
                .Failure(
                    "Attendance record already has a pending correction");
        }



        var scheduleValidationError =
            ValidateCorrectionAgainstSchedule(
                dto,
                attendance);

        if (scheduleValidationError != null)
        {
            return Result<AttendanceCorrectionDto>
                .Failure(scheduleValidationError);
        }



        var transactions =
            await _context.AttendanceTransactions
            .Where(x => x.AttendanceRecordId == attendance.Id)
            .ToListAsync(cancellationToken);

        var shiftTransactions =
            ScopeTransactions(transactions, dto.ShiftNumber);

        var oldCheckIn =
            shiftTransactions
            .FirstOrDefault(x =>
                x.Type == AttendanceTransactionType.CheckIn)
            ?.TransactionTime;

        var oldCheckOut =
            shiftTransactions
            .LastOrDefault(x =>
                x.Type == AttendanceTransactionType.CheckOut)
            ?.TransactionTime;

        TimeOnly? oldCheckInTime =
            oldCheckIn is null
                ? null
                : TimeOnly.FromDateTime(oldCheckIn.Value);

        TimeOnly? oldCheckOutTime =
            oldCheckOut is null
                ? null
                : TimeOnly.FromDateTime(oldCheckOut.Value);



        var correction = new AttendanceCorrection
        {
            AttendanceRecordId = attendance.Id,
            AttendanceRecord = attendance,


            OldCheckIn = oldCheckInTime,
            OldCheckOut = oldCheckOutTime,
            OldStatus = attendance.Status,


            NewCheckIn = dto.NewCheckIn,
            NewCheckOut = dto.NewCheckOut,
            NewStatus = dto.NewStatus,

            ShiftNumber = dto.ShiftNumber,

            Reason = dto.Reason,


            Status = AttendanceCorrectionStatus.Pending,


            RequestedByUserId = userId
        };



        await _context.AttendanceCorrections
            .AddAsync(
                correction,
                cancellationToken);



        await _context.SaveChangesAsync(
            cancellationToken);



        return Result<AttendanceCorrectionDto>
    .Succeeded(_mapper.Map<AttendanceCorrectionDto>(correction));
    }




    public async Task<Result<bool>> ApproveAsync(
     int correctionId,
     CancellationToken cancellationToken = default)
    {
        var userId = _currentUser.UserId;

        if (string.IsNullOrWhiteSpace(userId))
        {
            return Result<bool>.Failure("User not authenticated.");
        }

        var requestedByUserId =
            await _context.AttendanceCorrections
            .Where(x => x.Id == correctionId)
            .Select(x => x.RequestedByUserId)
            .FirstOrDefaultAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(requestedByUserId) &&
            string.Equals(
                requestedByUserId,
                userId,
                StringComparison.OrdinalIgnoreCase))
        {
            return Result<bool>.Failure(
                "You cannot approve your own attendance correction.");
        }

        await using var transaction =
            await _context.Database.BeginTransactionAsync(
                cancellationToken);

        try
        {
            var correction = await _context.AttendanceCorrections
                .Include(x => x.AttendanceRecord)
                .FirstOrDefaultAsync(
                    x => x.Id == correctionId,
                    cancellationToken);

            if (correction == null)
                return Result<bool>.Failure("Correction not found");

            if (correction.Status != AttendanceCorrectionStatus.Pending)
                return Result<bool>.Failure("Correction already processed");

            var attendance = correction.AttendanceRecord;

            var coveringPeriod =
                await _context.Database
                    .SqlQuery<PayrollPeriodLockRow>(
                        $"SELECT [Id], [Year], [Month], [Status] FROM [dbo].[PayrollPeriods] WITH (UPDLOCK, HOLDLOCK) WHERE [IsDeleted] = 0 AND [StartDate] <= {attendance.Date} AND [EndDate] >= {attendance.Date}")
                    .FirstOrDefaultAsync(cancellationToken);

            if (coveringPeriod != null &&
                (PayrollPeriodStatus)coveringPeriod.Status ==
                    PayrollPeriodStatus.Closed)
            {
                return Result<bool>.Failure(
                    "Cannot approve an attendance correction for closed payroll period " +
                    coveringPeriod.Year + "-" +
                    coveringPeriod.Month.ToString("00") + ".");
            }

            var transactions = await _context.AttendanceTransactions
                .Where(x => x.AttendanceRecordId == attendance.Id)
                .ToListAsync(cancellationToken);

            var shiftTransactions =
                ScopeTransactions(
                    transactions,
                    correction.ShiftNumber);

            var oldCheckIn =
                shiftTransactions
                .FirstOrDefault(x =>
                    x.Type == AttendanceTransactionType.CheckIn)
                ?.TransactionTime;


            var oldCheckOut =
                shiftTransactions
                .LastOrDefault(x =>
                    x.Type == AttendanceTransactionType.CheckOut)
                ?.TransactionTime;

            TimeOnly? currentCheckIn =
                oldCheckIn is null
                    ? null
                    : TimeOnly.FromDateTime(oldCheckIn.Value);

            TimeOnly? currentCheckOut =
                oldCheckOut is null
                    ? null
                    : TimeOnly.FromDateTime(oldCheckOut.Value);

            if (attendance.Status != correction.OldStatus ||
                currentCheckIn != correction.OldCheckIn ||
                currentCheckOut != correction.OldCheckOut)
            {
                return Result<bool>.Failure(
                    "Attendance record has changed since the correction was requested");
            }

            var claimed = await _context.AttendanceCorrections
                .Where(x =>
                    x.Id == correctionId &&
                    x.Status == AttendanceCorrectionStatus.Pending)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(
                        x => x.Status,
                        AttendanceCorrectionStatus.Approved),
                    cancellationToken);

            if (claimed == 0)
                return Result<bool>.Failure("Correction already processed");

            // =========================
            // CheckIn
            // =========================
            if (correction.NewCheckIn.HasValue)
            {
                var checkIn = shiftTransactions.FirstOrDefault(x =>
                    x.Type == AttendanceTransactionType.CheckIn);

                if (checkIn == null)
                {
                    checkIn = new AttendanceTransaction
                    {
                        AttendanceRecordId = attendance.Id,
                        ShiftNumber = correction.ShiftNumber,
                        Type = AttendanceTransactionType.CheckIn,
                        TransactionTime = attendance.Date.ToDateTime(
                            correction.NewCheckIn.Value)
                    };

                    await _context.AttendanceTransactions.AddAsync(
                        checkIn,
                        cancellationToken);
                }
                else
                {
                    checkIn.TransactionTime =
                        attendance.Date.ToDateTime(
                            correction.NewCheckIn.Value);
                }
            }

            // =========================
            // CheckOut
            // =========================
            if (correction.NewCheckOut.HasValue)
            {
                var checkOutDate = attendance.Date;

                if (correction.NewCheckIn.HasValue &&
                    correction.NewCheckOut.Value <
                    correction.NewCheckIn.Value)
                {
                    checkOutDate =
                        attendance.Date.AddDays(1);
                }

                var checkOut = shiftTransactions.LastOrDefault(x =>
                    x.Type == AttendanceTransactionType.CheckOut);

                if (checkOut == null)
                {
                    checkOut = new AttendanceTransaction
                    {
                        AttendanceRecordId = attendance.Id,
                        ShiftNumber = correction.ShiftNumber,
                        Type = AttendanceTransactionType.CheckOut,
                        TransactionTime = checkOutDate.ToDateTime(
                            correction.NewCheckOut.Value)
                    };

                    await _context.AttendanceTransactions.AddAsync(
                        checkOut,
                        cancellationToken);
                }
                else
                {
                    checkOut.TransactionTime =
                        checkOutDate.ToDateTime(
                            correction.NewCheckOut.Value);
                }
            }

            // =========================
            // Status
            // =========================
            if (correction.NewStatus.HasValue)
            {
                attendance.Status = correction.NewStatus.Value;
            }

            correction.Status = AttendanceCorrectionStatus.Approved;
            correction.ApprovedByUserId = userId;
            correction.ApprovedOn = DateTime.UtcNow;

            await _context.SaveChangesAsync(cancellationToken);

            var errors = new List<string>();

            await _calculator.CalculateAsync(
                attendance,
                errors,
                cancellationToken);

            await _context.SaveChangesAsync(cancellationToken);

            var recalculationWarnings =
                errors.Count == 0
                    ? "None"
                    : string.Join(Environment.NewLine, errors);

            var oldValues = new
            {
                Status = correction.OldStatus,
                CheckIn = oldCheckIn,
                CheckOut = oldCheckOut
            };

            var newValues = new
            {
                Status = AttendanceCorrectionStatus.Approved,
                CheckIn = correction.NewCheckIn,
                CheckOut = correction.NewCheckOut,
                correction.Reason,
                correction.ApprovedByUserId,
                correction.ApprovedOn,
                RecalculationWarnings = recalculationWarnings
            };

            await _auditService.LogAsync(
        "Approve",
        "AttendanceCorrection",
        correction.Id.ToString(),
        oldValues,
        newValues,
        cancellationToken);

            await transaction.CommitAsync(cancellationToken);

            return Result<bool>.Succeeded(true);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);

            throw;
        }
    }





    public async Task<Result<bool>> RejectAsync(
        int correctionId,
        string rejectionReason,
        CancellationToken cancellationToken = default)
    {
        var currentUserId = _currentUser.UserId;

        var requestedByUserId =
            await _context.AttendanceCorrections
            .Where(x => x.Id == correctionId)
            .Select(x => x.RequestedByUserId)
            .FirstOrDefaultAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(requestedByUserId) &&
            string.Equals(
                requestedByUserId,
                currentUserId,
                StringComparison.OrdinalIgnoreCase))
        {
            return Result<bool>.Failure(
                "You cannot reject your own attendance correction.");
        }

        var validationResult = await _rejectValidator.ValidateAsync(
            new RejectAttendanceCorrectionDto
            {
                CorrectionId = correctionId,
                RejectionReason = rejectionReason
            },
            cancellationToken);

        if (!validationResult.IsValid)
        {
            return Result<bool>
                .Failure(
                    string.Join(
                        Environment.NewLine,
                        validationResult.Errors.Select(x => x.ErrorMessage)));
        }

        await using var transaction =
            await _context.Database.BeginTransactionAsync(
                cancellationToken);

        try
        {
            var correction =
                await _context.AttendanceCorrections
                .FirstOrDefaultAsync(
                    x => x.Id == correctionId,
                    cancellationToken);



            if (correction == null)
            {
                return Result<bool>
                    .Failure("Correction not found");
            }



            if (correction.Status != AttendanceCorrectionStatus.Pending)
            {
                return Result<bool>
                    .Failure("Correction already processed");
            }

            var claimed = await _context.AttendanceCorrections
                .Where(x =>
                    x.Id == correctionId &&
                    x.Status == AttendanceCorrectionStatus.Pending)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(
                            x => x.Status,
                            AttendanceCorrectionStatus.Rejected)
                        .SetProperty(
                            x => x.RejectionReason,
                            rejectionReason),
                    cancellationToken);

            if (claimed == 0)
                return Result<bool>.Failure("Correction already processed");



            correction.Status =
                AttendanceCorrectionStatus.Rejected;



            correction.RejectionReason =
                rejectionReason;

            var oldValues = new
            {
                Status = AttendanceCorrectionStatus.Pending
            };

            var newValues = new
            {
                Status = AttendanceCorrectionStatus.Rejected,
                correction.RejectionReason
            };

            await _context.SaveChangesAsync(
                cancellationToken);

            await _auditService.LogAsync(
            "Reject",
            "AttendanceCorrection",
            correction.Id.ToString(),
            oldValues,
            newValues,
            cancellationToken);

            await transaction.CommitAsync(cancellationToken);



            return Result<bool>
                .Succeeded(true);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);

            throw;
        }
    }




    public async Task<Result<List<AttendanceCorrectionDto>>> GetPendingAsync(
        CancellationToken cancellationToken = default)
    {
        var result = await _context.AttendanceCorrections
    .Include(x => x.AttendanceRecord)
        .ThenInclude(x => x.Employee)
            .ThenInclude(x => x.User)
    .Where(x => x.Status == AttendanceCorrectionStatus.Pending)
    .ProjectTo<AttendanceCorrectionDto>(_mapper.ConfigurationProvider)
    .ToListAsync(cancellationToken);



        if (result == null)
        {
            return Result<List<AttendanceCorrectionDto>>
                .Failure("Correction not found");
        }

        return Result<List<AttendanceCorrectionDto>>
            .Succeeded(result);
    }



    // Snapshot and punch-update scoping must agree: None means the whole
    // day (additional time), while First/Second must only ever see their
    // own punches. Ordering by TransactionTime makes First/Last
    // deterministic even when the database returns rows in another order.
    private static List<AttendanceTransaction> ScopeTransactions(
        IEnumerable<AttendanceTransaction> transactions,
        ShiftNumber shiftNumber)
    {
        var scopedTransactions =
            shiftNumber == ShiftNumber.None
                ? transactions
                : transactions.Where(x =>
                    x.ShiftNumber == shiftNumber);

        return scopedTransactions
            .OrderBy(x => x.TransactionTime)
            .ToList();
    }




    private static string? ValidateCorrectionAgainstSchedule(
        CreateAttendanceCorrectionDto dto,
        AttendanceRecord attendance)
    {
        if (!Enum.IsDefined(typeof(ShiftNumber), dto.ShiftNumber))
        {
            return "Shift number is not a valid shift.";
        }

        if (!dto.NewCheckIn.HasValue &&
            !dto.NewCheckOut.HasValue)
        {
            return null;
        }

        var schedule =
            attendance.Employee.WorkSchedule;

        if (schedule == null)
        {
            return "Employee does not have a work schedule.";
        }

        if (dto.ShiftNumber == ShiftNumber.First ||
            dto.ShiftNumber == ShiftNumber.Second)
        {
            return ValidateNormalCorrection(
                dto,
                schedule);
        }

        return ValidateAdditionalTime(
            dto,
            schedule,
            attendance.Date);
    }




    private static string? ValidateNormalCorrection(
        CreateAttendanceCorrectionDto dto,
        WorkSchedule schedule)
    {
        TimeOnly shiftStart;
        TimeOnly shiftEnd;

        if (dto.ShiftNumber == ShiftNumber.First)
        {
            shiftStart = schedule.FirstShiftStart;
            shiftEnd = schedule.FirstShiftEnd;
        }
        else
        {
            if (!schedule.SecondShiftStart.HasValue ||
                !schedule.SecondShiftEnd.HasValue)
            {
                return "The selected shift is not available in this work schedule.";
            }

            shiftStart = schedule.SecondShiftStart.Value;
            shiftEnd = schedule.SecondShiftEnd.Value;
        }

        if (shiftEnd <= shiftStart)
        {
            return ValidateOvernightCorrection(
                dto,
                shiftStart,
                shiftEnd);
        }

        if (dto.NewCheckIn.HasValue &&
            (dto.NewCheckIn.Value < shiftStart ||
             dto.NewCheckIn.Value > shiftEnd))
        {
            return "Correction time must be inside the selected shift.";
        }

        if (dto.NewCheckOut.HasValue &&
            (dto.NewCheckOut.Value < shiftStart ||
             dto.NewCheckOut.Value > shiftEnd))
        {
            return "Correction time must be inside the selected shift.";
        }

        if (dto.NewCheckIn.HasValue &&
            dto.NewCheckOut.HasValue &&
            dto.NewCheckIn.Value >= dto.NewCheckOut.Value)
        {
            return "New check-out must be after new check-in.";
        }

        return null;
    }




    private static string? ValidateOvernightCorrection(
        CreateAttendanceCorrectionDto dto,
        TimeOnly shiftStart,
        TimeOnly shiftEnd)
    {
        if (dto.NewCheckIn.HasValue &&
            !IsInsideOvernightShiftWindow(
                dto.NewCheckIn.Value,
                shiftStart,
                shiftEnd))
        {
            return "Correction time must be inside the selected shift.";
        }

        if (dto.NewCheckOut.HasValue &&
            !IsInsideOvernightShiftWindow(
                dto.NewCheckOut.Value,
                shiftStart,
                shiftEnd))
        {
            return "Correction time must be inside the selected shift.";
        }

        if (dto.NewCheckIn.HasValue &&
            dto.NewCheckOut.HasValue)
        {
            var checkInOffset =
                MinutesAfterShiftStart(
                    dto.NewCheckIn.Value,
                    shiftStart);

            var checkOutOffset =
                MinutesAfterShiftStart(
                    dto.NewCheckOut.Value,
                    shiftStart);

            if (checkOutOffset <= checkInOffset)
            {
                return "New check-out must be after new check-in.";
            }
        }

        return null;
    }




    private static bool IsInsideOvernightShiftWindow(
        TimeOnly time,
        TimeOnly shiftStart,
        TimeOnly shiftEnd)
    {
        return time >= shiftStart ||
               time <= shiftEnd;
    }




    private static int MinutesAfterShiftStart(
        TimeOnly time,
        TimeOnly shiftStart)
    {
        var minutes =
            (int)(time.ToTimeSpan() -
                  shiftStart.ToTimeSpan()).TotalMinutes;

        return minutes < 0
            ? minutes + (24 * 60)
            : minutes;
    }




    private static string? ValidateAdditionalTime(
        CreateAttendanceCorrectionDto dto,
        WorkSchedule schedule,
        DateOnly date)
    {
        if (dto.NewCheckIn.HasValue &&
            dto.NewCheckOut.HasValue &&
            dto.NewCheckOut.Value < dto.NewCheckIn.Value)
        {
            return "New check-out must be after new check-in.";
        }

        var intervalStart =
            date.ToDateTime(
                dto.NewCheckIn ??
                dto.NewCheckOut!.Value);

        var intervalEnd =
            date.ToDateTime(
                dto.NewCheckOut ??
                dto.NewCheckIn!.Value);

        if (IsOverlappingOfficialShift(
                intervalStart,
                intervalEnd,
                schedule))
        {
            return "Additional time must not overlap any official shift.";
        }

        return null;
    }




    private static bool IsOverlappingOfficialShift(
        DateTime startDateTime,
        DateTime endDateTime,
        WorkSchedule schedule)
    {
        var currentDate =
            DateOnly.FromDateTime(startDateTime);

        var endDate =
            DateOnly.FromDateTime(endDateTime);

        while (currentDate <= endDate)
        {
            var firstShiftStart =
                currentDate.ToDateTime(
                    schedule.FirstShiftStart);

            var firstShiftEnd =
                CreateShiftEndDateTime(
                    currentDate,
                    schedule.FirstShiftStart,
                    schedule.FirstShiftEnd);

            if (IsOverlapping(
                    startDateTime,
                    endDateTime,
                    firstShiftStart,
                    firstShiftEnd))
            {
                return true;
            }

            if (schedule.SecondShiftStart.HasValue &&
                schedule.SecondShiftEnd.HasValue)
            {
                var secondShiftStart =
                    currentDate.ToDateTime(
                        schedule.SecondShiftStart.Value);

                var secondShiftEnd =
                    CreateShiftEndDateTime(
                        currentDate,
                        schedule.SecondShiftStart.Value,
                        schedule.SecondShiftEnd.Value);

                if (IsOverlapping(
                        startDateTime,
                        endDateTime,
                        secondShiftStart,
                        secondShiftEnd))
                {
                    return true;
                }
            }

            currentDate =
                currentDate.AddDays(1);
        }

        return false;
    }




    private static DateTime CreateShiftEndDateTime(
        DateOnly date,
        TimeOnly shiftStart,
        TimeOnly shiftEnd)
    {
        var start =
            date.ToDateTime(shiftStart);

        var end =
            date.ToDateTime(shiftEnd);

        if (shiftEnd <= shiftStart)
        {
            end = end.AddDays(1);
        }

        return end;
    }




    private static bool IsOverlapping(
        DateTime start,
        DateTime end,
        DateTime shiftStart,
        DateTime shiftEnd)
    {
        return start < shiftEnd &&
               end > shiftStart;
    }

    private sealed class PayrollPeriodLockRow
    {
        public int Id { get; set; }

        public int Year { get; set; }

        public int Month { get; set; }

        public int Status { get; set; }
    }
}
