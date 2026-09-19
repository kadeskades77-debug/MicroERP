using AutoMapper;
using AutoMapper.QueryableExtensions;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Features.EmployeeAttendance.WorkSchedules.DTOs;
using MicroERP.Application.Features.EmployeeAttendance.WorkSchedules.Interfaces;
using MicroERP.Application.Features.Employees.DTOs;
using MicroERP.Application.Common.Mappings;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Persistence.Queries;

public class WorkScheduleQueries : IWorkScheduleQueries
{
    private readonly IApplicationDbContext _context;
    private readonly IMapper _mapper;


    public WorkScheduleQueries(
        IApplicationDbContext context,
        IMapper mapper)
    {
        _context = context;
        _mapper = mapper;
    }



    public async Task<WorkScheduleDto?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        var schedule = await _context.WorkSchedules
            .Where(x => x.Id == id)
            .ProjectTo<WorkScheduleDto>(_mapper.ConfigurationProvider)
            .FirstOrDefaultAsync(cancellationToken);

        if (schedule != null)
        {
            schedule.EmployeeCount = await _context.Employees
                .CountAsync(x => x.WorkScheduleId == id, cancellationToken);
        }

        return schedule;
    }



    public async Task<List<WorkScheduleDto>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        var schedules = await _context.WorkSchedules
            .ProjectTo<WorkScheduleDto>(_mapper.ConfigurationProvider)
            .ToListAsync(cancellationToken);

        var scheduleIds = schedules.Select(x => x.Id).ToList();

        var counts = await _context.Employees
            .Where(x => x.WorkScheduleId.HasValue && scheduleIds.Contains(x.WorkScheduleId.Value))
            .GroupBy(x => x.WorkScheduleId!.Value)
            .Select(g => new { ScheduleId = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var countMap = counts.ToDictionary(x => x.ScheduleId, x => x.Count);

        foreach (var schedule in schedules)
        {
            schedule.EmployeeCount = countMap.GetValueOrDefault(schedule.Id, 0);
        }

        return schedules;
    }

    public async Task<List<WorkScheduleDto>> GetFilteredAsync(
        WorkScheduleFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        var query = _context.WorkSchedules.AsQueryable();

        if (!string.IsNullOrWhiteSpace(filter.Name))
            query = query.Where(x => x.Name.Contains(filter.Name));

        if (filter.IsDefault.HasValue)
            query = query.Where(x => x.IsDefault == filter.IsDefault.Value);

        var schedules = await query
            .ProjectTo<WorkScheduleDto>(_mapper.ConfigurationProvider)
            .ToListAsync(cancellationToken);

        var scheduleIds = schedules.Select(x => x.Id).ToList();

        var counts = await _context.Employees
            .Where(x => x.WorkScheduleId.HasValue && scheduleIds.Contains(x.WorkScheduleId.Value))
            .GroupBy(x => x.WorkScheduleId!.Value)
            .Select(g => new { ScheduleId = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var countMap = counts.ToDictionary(x => x.ScheduleId, x => x.Count);

        foreach (var schedule in schedules)
        {
            schedule.EmployeeCount = countMap.GetValueOrDefault(schedule.Id, 0);
        }

        return schedules;
    }

    public async Task<List<EmployeeListDto>> GetEmployeesByScheduleIdAsync(
        int scheduleId,
        CancellationToken cancellationToken = default)
    {
        return await _context.Employees
            .Where(x => x.WorkScheduleId == scheduleId)
            .Include(x => x.User)
            .Include(x => x.Department)
            .Include(x => x.Position)
            .Select(x => x.ToListDto())
            .ToListAsync(cancellationToken);
    }
}