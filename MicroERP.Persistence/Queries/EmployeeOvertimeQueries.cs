using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs.Overtime;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.Interfaces;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Persistence.Queries;

public class EmployeeOvertimeQueries
    : IEmployeeOvertimeQueries
{
    private const int DefaultPageSize = 100;
    private const int MaxPageSize = 200;

    private readonly IApplicationDbContext _context;


    public EmployeeOvertimeQueries(
        IApplicationDbContext context)
    {
        _context = context;
    }


    private static (int PageNumber, int PageSize) NormalizePagination(
        int pageNumber,
        int pageSize)
    {
        var normalizedPageNumber =
            pageNumber < 1
                ? 1
                : pageNumber;

        var normalizedPageSize =
            pageSize < 1
                ? DefaultPageSize
                : Math.Min(pageSize, MaxPageSize);

        return (
            normalizedPageNumber,
            normalizedPageSize);
    }


    private static int CalculateSkip(
        int pageNumber,
        int pageSize)
    {
        var skip =
            (long)(pageNumber - 1) * pageSize;

        return skip > int.MaxValue
            ? int.MaxValue
            : (int)skip;
    }



    public async Task<Result<EmployeeOvertimeDto>> GetByIdAsync(int id,
        CancellationToken cancellationToken = default)
    {
        var result =
            await _context.EmployeeOvertimes
            .AsNoTracking()
            .Where(x =>
                x.Id == id )
            .Select(x => new EmployeeOvertimeDto
            {
                Id = x.Id,

                EmployeeId =
                    x.EmployeeId,

                EmployeeName =
                    x.Employee.User.FullName,

                StartDateTime =
                    x.StartDateTime,

                EndDateTime =
                    x.EndDateTime,

                TotalMinutes =
                    x.TotalMinutes,

                HourlyRate =
                    x.HourlyRate,

                Multiplier =
                    x.Multiplier,

                Amount =
                    x.Amount,

                Type =
                    x.Type,

                Status =
                    x.Status,

                Source=x.Source,

                Reason =
                    x.Reason,

                IsPaid =
                    x.IsPaid
            })
            .FirstOrDefaultAsync(cancellationToken);



        if (result == null)
        {
            return Result<EmployeeOvertimeDto>
                .Failure(
                "Overtime request not found.");
        }



        return Result<EmployeeOvertimeDto>
            .Succeeded(result);
    }


    public async Task<Result<List<EmployeeOvertimeDto>>> GetAllAsync(
    CancellationToken cancellationToken = default,
    int pageNumber = 1,
    int pageSize = DefaultPageSize)
    {
        var (normalizedPageNumber, normalizedPageSize) =
            NormalizePagination(
                pageNumber,
                pageSize);

        var query = Query();

        var totalCount =
            await query.CountAsync(cancellationToken);

        var result =
            await query
            .OrderByDescending(x => x.StartDateTime)
            .ThenByDescending(x => x.Id)
            .Skip(CalculateSkip(
                normalizedPageNumber,
                normalizedPageSize))
            .Take(normalizedPageSize)
            .ToListAsync(cancellationToken);


        return Paged(
            result,
            totalCount,
            normalizedPageNumber,
            normalizedPageSize);
    }



    public async Task<Result<List<EmployeeOvertimeDto>>> GetEmployeeHistoryAsync(int employeeId,
        CancellationToken cancellationToken = default,
        int pageNumber = 1,
        int pageSize = DefaultPageSize)
    {
        var (normalizedPageNumber, normalizedPageSize) =
            NormalizePagination(
                pageNumber,
                pageSize);

        var query =
            Query()
            .Where(x =>
                x.EmployeeId == employeeId);

        var totalCount =
            await query.CountAsync(cancellationToken);

        var result =
            await query
            .OrderByDescending(x => x.StartDateTime)
            .ThenByDescending(x => x.Id)
            .Skip(CalculateSkip(
                normalizedPageNumber,
                normalizedPageSize))
            .Take(normalizedPageSize)
            .ToListAsync(cancellationToken);



        return Paged(
            result,
            totalCount,
            normalizedPageNumber,
            normalizedPageSize);
    }



    public async Task<Result<List<EmployeeOvertimeDto>>> GetPendingAsync(
        CancellationToken cancellationToken = default,
        int pageNumber = 1,
        int pageSize = DefaultPageSize)
    {
        var (normalizedPageNumber, normalizedPageSize) =
            NormalizePagination(
                pageNumber,
                pageSize);

        var query =
            Query()
            .Where(x =>
                x.Status == OvertimeStatus.Pending);

        var totalCount =
            await query.CountAsync(cancellationToken);

        var result =
            await query
            .OrderBy(x => x.StartDateTime)
            .ThenBy(x => x.Id)
            .Skip(CalculateSkip(
                normalizedPageNumber,
                normalizedPageSize))
            .Take(normalizedPageSize)
            .ToListAsync(cancellationToken);



        return Paged(
            result,
            totalCount,
            normalizedPageNumber,
            normalizedPageSize);
    }



    public async Task<Result<List<EmployeeOvertimeDto>>> GetUnpaidAsync(
        CancellationToken cancellationToken = default,
        int pageNumber = 1,
        int pageSize = DefaultPageSize)
    {
        var (normalizedPageNumber, normalizedPageSize) =
            NormalizePagination(
                pageNumber,
                pageSize);

        var query =
            Query()
            .Where(x =>
                x.Status == OvertimeStatus.Approved &&
                !x.IsPaid);

        var totalCount =
            await query.CountAsync(cancellationToken);

        var result =
            await query
            .OrderBy(x => x.StartDateTime)
            .ThenBy(x => x.Id)
            .Skip(CalculateSkip(
                normalizedPageNumber,
                normalizedPageSize))
            .Take(normalizedPageSize)
            .ToListAsync(cancellationToken);



        return Paged(
            result,
            totalCount,
            normalizedPageNumber,
            normalizedPageSize);
    }


    private static Result<List<EmployeeOvertimeDto>> Paged(
        List<EmployeeOvertimeDto> items,
        int totalCount,
        int pageNumber,
        int pageSize)
    {
        var result =
            Result<List<EmployeeOvertimeDto>>
                .Succeeded(items);

        result.TotalCount = totalCount;
        result.PageNumber = pageNumber;
        result.PageSize = pageSize;

        return result;
    }


    private IQueryable<EmployeeOvertimeDto> Query()
    {
        return _context.EmployeeOvertimes
            .AsNoTracking()
            .Select(x => new EmployeeOvertimeDto
            {
                Id = x.Id,

                EmployeeId =
                    x.EmployeeId,

                EmployeeName =
                    x.Employee.User.FullName,

                StartDateTime =
                    x.StartDateTime,

                EndDateTime =
                    x.EndDateTime,

                TotalMinutes =
                    x.TotalMinutes,

                HourlyRate =
                    x.HourlyRate,

                Multiplier =
                    x.Multiplier,

                Amount =
                    x.Amount,

                Type =
                    x.Type,

                Status =
                    x.Status,
                Source = x.Source,

                Reason =
                    x.Reason,

                IsPaid =
                    x.IsPaid
            });
    }

}