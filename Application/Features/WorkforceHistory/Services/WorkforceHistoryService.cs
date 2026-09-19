using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.WorkforceHistory.DTOs;
using MicroERP.Application.Features.WorkforceHistory.Interfaces;
using MicroERP.Domain.Audit;
using WorkforceHistoryEntity = MicroERP.Domin.Entities.Employees.WorkforceHistory;

namespace MicroERP.Application.Features.WorkforceHistory.Services;

public class WorkforceHistoryService : IWorkforceHistoryService
{
    private readonly IApplicationDbContext _context;
    private readonly IWorkforceHistoryQueries _workforceHistoryQueries;
    private readonly IAuditService _auditService;

    public WorkforceHistoryService(
        IApplicationDbContext context,
        IWorkforceHistoryQueries workforceHistoryQueries,
        IAuditService auditService)
    {
        _context = context;
        _workforceHistoryQueries = workforceHistoryQueries;
        _auditService = auditService;
    }

    public async Task<Result<WorkforceHistoryDto>> CreateAsync(
        CreateWorkforceHistoryDto dto,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (await _workforceHistoryQueries.ExistsAsync(
                    dto.Year, dto.Month, null, cancellationToken))
            {
                return Result<WorkforceHistoryDto>.Failure(
                    "A workforce history record for this month already exists.");
            }

            var workforceHistory = new WorkforceHistoryEntity
            {
                Year = dto.Year,
                Month = dto.Month,
                EmployeeCount = dto.EmployeeCount
            };

            _context.WorkforceHistories.Add(workforceHistory);
            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                AuditActions.Create,
                nameof(WorkforceHistoryEntity),
                workforceHistory.Id.ToString(),
                null,
                new
                {
                    workforceHistory.Year,
                    workforceHistory.Month,
                    workforceHistory.EmployeeCount
                },
                cancellationToken);

            return Result<WorkforceHistoryDto>.Succeeded(
                ToDto(workforceHistory),
                "Workforce history record created successfully.");
        }
        catch (Exception)
        {
            return Result<WorkforceHistoryDto>.Failure(
                "An unexpected error occurred.");
        }
    }

    public async Task<Result<WorkforceHistoryDto>> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var workforceHistory =
                await _workforceHistoryQueries.GetByIdAsync(id, cancellationToken);

            if (workforceHistory is null)
                return Result<WorkforceHistoryDto>.Failure(
                    "Workforce history record not found.");

            return Result<WorkforceHistoryDto>.Succeeded(
                ToDto(workforceHistory));
        }
        catch (Exception)
        {
            return Result<WorkforceHistoryDto>.Failure(
                "An unexpected error occurred.");
        }
    }

    public async Task<Result<List<WorkforceHistoryListDto>>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            var records =
                await _workforceHistoryQueries.GetAllAsync(cancellationToken);

            var result = records.Select(x => new WorkforceHistoryListDto
            {
                Id = x.Id,
                Year = x.Year,
                Month = x.Month,
                EmployeeCount = x.EmployeeCount,
                IsActive = x.IsActive
            }).ToList();

            return Result<List<WorkforceHistoryListDto>>.Succeeded(result);
        }
        catch (Exception)
        {
            return Result<List<WorkforceHistoryListDto>>.Failure(
                "An unexpected error occurred.");
        }
    }

    public async Task<Result> UpdateAsync(
        int id,
        UpdateWorkforceHistoryDto dto,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var workforceHistory =
                await _workforceHistoryQueries.GetByIdAsync(id, cancellationToken);

            if (workforceHistory is null)
                return Result.Failure("Workforce history record not found.");

            var oldValues = new
            {
                workforceHistory.Year,
                workforceHistory.Month,
                workforceHistory.EmployeeCount
            };

            if (dto.Year.HasValue && dto.Month.HasValue)
            {
                if (await _workforceHistoryQueries.ExistsAsync(
                        dto.Year.Value, dto.Month.Value, id, cancellationToken))
                {
                    return Result.Failure(
                        "A workforce history record for this month already exists.");
                }
                workforceHistory.Year = dto.Year.Value;
                workforceHistory.Month = dto.Month.Value;
            }

            if (dto.EmployeeCount.HasValue)
                workforceHistory.EmployeeCount = dto.EmployeeCount.Value;

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                AuditActions.Update,
                nameof(WorkforceHistoryEntity),
                workforceHistory.Id.ToString(),
                oldValues,
                new
                {
                    workforceHistory.Year,
                    workforceHistory.Month,
                    workforceHistory.EmployeeCount
                },
                cancellationToken);

            return Result.Succeeded(
                "Workforce history record updated successfully.");
        }
        catch (Exception)
        {
            return Result.Failure("An unexpected error occurred.");
        }
    }

    public async Task<Result> DeleteAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var workforceHistory =
                await _workforceHistoryQueries.GetByIdAsync(id, cancellationToken);

            if (workforceHistory is null)
                return Result.Failure("Workforce history record not found.");

            var oldValues = new
            {
                workforceHistory.IsActive,
                workforceHistory.IsDeleted
            };

            workforceHistory.IsDeleted = true;
            workforceHistory.IsActive = false;

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                AuditActions.Delete,
                nameof(WorkforceHistoryEntity),
                workforceHistory.Id.ToString(),
                oldValues,
                new
                {
                    workforceHistory.IsActive,
                    workforceHistory.IsDeleted
                },
                cancellationToken);

            return Result.Succeeded(
                "Workforce history record deleted successfully.");
        }
        catch (Exception)
        {
            return Result.Failure("An unexpected error occurred.");
        }
    }

    private static WorkforceHistoryDto ToDto(WorkforceHistoryEntity workforceHistory)
    {
        return new WorkforceHistoryDto
        {
            Id = workforceHistory.Id,
            Year = workforceHistory.Year,
            Month = workforceHistory.Month,
            EmployeeCount = workforceHistory.EmployeeCount,
            IsActive = workforceHistory.IsActive
        };
    }
}
