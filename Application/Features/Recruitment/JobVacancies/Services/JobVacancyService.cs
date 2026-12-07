using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Notifications.DTOs;
using MicroERP.Application.Features.Notifications.Interfaces;
using MicroERP.Application.Features.Recruitment.JobVacancies.DTOs;
using MicroERP.Application.Features.Recruitment.JobVacancies.Interfaces;
using MicroERP.Domain.Audit;
using MicroERP.Domin.Entities.Recruitment;
using MicroERP.Domin.Enums;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MicroERP.Application.Features.Recruitment.JobVacancies.Services;

public class JobVacancyService : IJobVacancyService
{
    private readonly IApplicationDbContext _context;
    private readonly IJobVacancyQueries _jobVacancyQueries;
    private readonly IAuditService _auditService;
    private readonly INotificationService _notificationService;
    private readonly ILogger<JobVacancyService> _logger;

    public JobVacancyService(
        IApplicationDbContext context,
        IJobVacancyQueries jobVacancyQueries,
        IAuditService auditService,
        INotificationService notificationService,
        ILogger<JobVacancyService> logger)
    {
        _context = context;
        _jobVacancyQueries = jobVacancyQueries;
        _auditService = auditService;
        _notificationService = notificationService;
        _logger = logger;
    }

    // TR_TRG_JobVacancies_OpeningsGuard rejects reductions of
    // NumberOfOpenings below the current hired count with SQL error
    // 50002 (migration 20261011120000).
    private const int OpeningsGuardTriggerErrorNumber = 50002;

    private const string OpeningsBelowHiredMessage =
        "Number of openings cannot be reduced below the " +
        "current hired count.";

    private static bool IsSqlTriggerRejection(
        Exception exception,
        int errorNumber)
    {
        for (Exception? current = exception;
             current is not null;
             current = current.InnerException)
        {
            if (current is SqlException sqlException &&
                sqlException.Number == errorNumber)
            {
                return true;
            }
        }

        return false;
    }

    public async Task<Result<JobVacancyDto>> CreateAsync(
        CreateJobVacancyDto dto,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var code = dto.Code.Trim().ToUpperInvariant();

            if (await _jobVacancyQueries.CodeExistsAsync(
                    code,
                    null,
                    cancellationToken))
            {
                return Result<JobVacancyDto>.Failure(
                    "Job vacancy code already exists.");
            }

            if (dto.DepartmentId <= 0 ||
                !await _jobVacancyQueries.DepartmentExistsAsync(
                    dto.DepartmentId,
                    cancellationToken))
            {
                return Result<JobVacancyDto>.Failure(
                    "Department not found.");
            }

            if (dto.PositionId <= 0 ||
                !await _jobVacancyQueries.PositionExistsAsync(
                    dto.PositionId,
                    cancellationToken))
            {
                return Result<JobVacancyDto>.Failure(
                    "Position not found.");
            }

            if (!Enum.IsDefined(dto.EmploymentType))
            {
                return Result<JobVacancyDto>.Failure(
                    "Invalid employment type.");
            }

            if (dto.NumberOfOpenings < 1)
            {
                return Result<JobVacancyDto>.Failure(
                    "Number of openings must be at least 1.");
            }

            var salaryError =
                ValidateSalaryRange(
                    dto.MinSalary,
                    dto.MaxSalary);

            if (salaryError is not null)
            {
                return Result<JobVacancyDto>.Failure(
                    salaryError);
            }

            if (dto.HiringManagerEmployeeId.HasValue &&
                !await _jobVacancyQueries.EmployeeExistsAsync(
                    dto.HiringManagerEmployeeId.Value,
                    cancellationToken))
            {
                return Result<JobVacancyDto>.Failure(
                    "Hiring manager employee not found.");
            }

            if (dto.RecruiterEmployeeId.HasValue &&
                !await _jobVacancyQueries.EmployeeExistsAsync(
                    dto.RecruiterEmployeeId.Value,
                    cancellationToken))
            {
                return Result<JobVacancyDto>.Failure(
                    "Recruiter employee not found.");
            }

            var vacancy = new JobVacancy
            {
                Code = code,
                TitleAr = dto.TitleAr.Trim(),
                TitleEn = dto.TitleEn.Trim(),
                DescriptionAr =
                    NormalizeOptional(dto.DescriptionAr),
                DescriptionEn =
                    NormalizeOptional(dto.DescriptionEn),
                Requirements =
                    NormalizeOptional(dto.Requirements),
                DepartmentId = dto.DepartmentId,
                PositionId = dto.PositionId,
                EmploymentType = dto.EmploymentType,
                NumberOfOpenings = dto.NumberOfOpenings,
                Location = NormalizeOptional(dto.Location),
                MinSalary = dto.MinSalary,
                MaxSalary = dto.MaxSalary,
                HiringManagerEmployeeId =
                    dto.HiringManagerEmployeeId,
                RecruiterEmployeeId =
                    dto.RecruiterEmployeeId,
                ExpiresOn = NormalizeUtc(dto.ExpiresOn),
                Notes = NormalizeOptional(dto.Notes),
                Status = VacancyStatus.Draft
            };

            _context.JobVacancies.Add(vacancy);

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                AuditActions.Create,
                nameof(JobVacancy),
                vacancy.Id.ToString(),
                null,
                new
                {
                    vacancy.Code,
                    vacancy.TitleAr,
                    vacancy.TitleEn,
                    vacancy.DepartmentId,
                    vacancy.PositionId,
                    vacancy.EmploymentType,
                    vacancy.NumberOfOpenings,
                    vacancy.Status,
                    vacancy.IsActive
                },
                cancellationToken);

            return Result<JobVacancyDto>.Succeeded(
                ToDto(vacancy),
                "Job vacancy created successfully.");
        }
        catch (Exception)
        {
            return Result<JobVacancyDto>.Failure(
                "An unexpected error occurred.");
        }
    }

    public async Task<Result<JobVacancyDto>> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var vacancy =
                await _jobVacancyQueries.GetByIdAsync(
                    id,
                    cancellationToken);

            if (vacancy is null)
                return Result<JobVacancyDto>.Failure(
                    "Job vacancy not found.");

            return Result<JobVacancyDto>.Succeeded(
                ToDto(vacancy));
        }
        catch (Exception)
        {
            return Result<JobVacancyDto>.Failure(
                "An unexpected error occurred.");
        }
    }

    public async Task<
        Result<PagedResult<JobVacancyListDto>>> GetAllAsync(
        string? search,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var paged =
                await _jobVacancyQueries.GetPagedAsync(
                    search,
                    pageNumber,
                    pageSize,
                    cancellationToken);

            var items =
                paged.Items
                    .Select(ToListDto)
                    .ToList();

            return Result<PagedResult<JobVacancyListDto>>
                .Succeeded(
                    new PagedResult<JobVacancyListDto>(
                        items,
                        paged.TotalCount,
                        paged.PageNumber,
                        paged.PageSize));
        }
        catch (Exception)
        {
            return Result<PagedResult<JobVacancyListDto>>
                .Failure("An unexpected error occurred.");
        }
    }

    public async Task<
        Result<PagedResult<JobVacancyListDto>>> GetDeletedAsync(
        string? search,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var paged =
                await _jobVacancyQueries
                    .GetDeletedPagedAsync(
                        search,
                        pageNumber,
                        pageSize,
                        cancellationToken);

            var items =
                paged.Items
                    .Select(ToListDto)
                    .ToList();

            return Result<PagedResult<JobVacancyListDto>>
                .Succeeded(
                    new PagedResult<JobVacancyListDto>(
                        items,
                        paged.TotalCount,
                        paged.PageNumber,
                        paged.PageSize));
        }
        catch (Exception)
        {
            return Result<PagedResult<JobVacancyListDto>>
                .Failure("An unexpected error occurred.");
        }
    }

    public async Task<Result> UpdateAsync(
        int id,
        UpdateJobVacancyDto dto,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var vacancy =
                await _jobVacancyQueries.GetByIdAsync(
                    id,
                    cancellationToken);

            if (vacancy is null)
                return Result.Failure(
                    "Job vacancy not found.");

            if (vacancy.Status == VacancyStatus.Closed ||
                vacancy.Status == VacancyStatus.Cancelled)
            {
                return Result.Failure(
                    "Cannot update a closed or cancelled vacancy.");
            }

            var code = vacancy.Code;

            if (!string.IsNullOrWhiteSpace(dto.Code))
            {
                code = dto.Code.Trim().ToUpperInvariant();

                if (!string.Equals(
                        vacancy.Code,
                        code,
                        StringComparison.OrdinalIgnoreCase) &&
                    await _jobVacancyQueries.CodeExistsAsync(
                        code,
                        id,
                        cancellationToken))
                {
                    return Result.Failure(
                        "Job vacancy code already exists.");
                }
            }

            if (dto.DepartmentId.HasValue &&
                !await _jobVacancyQueries.DepartmentExistsAsync(
                    dto.DepartmentId.Value,
                    cancellationToken))
            {
                return Result.Failure(
                    "Department not found.");
            }

            if (dto.PositionId.HasValue &&
                !await _jobVacancyQueries.PositionExistsAsync(
                    dto.PositionId.Value,
                    cancellationToken))
            {
                return Result.Failure(
                    "Position not found.");
            }

            if (dto.EmploymentType.HasValue &&
                !Enum.IsDefined(dto.EmploymentType.Value))
            {
                return Result.Failure(
                    "Invalid employment type.");
            }

            if (dto.NumberOfOpenings.HasValue &&
                dto.NumberOfOpenings.Value < 1)
            {
                return Result.Failure(
                    "Number of openings must be at least 1.");
            }

            var salaryError =
                ValidateSalaryRange(
                    dto.MinSalary,
                    dto.MaxSalary,
                    vacancy.MinSalary,
                    vacancy.MaxSalary);

            if (salaryError is not null)
            {
                return Result.Failure(salaryError);
            }

            if (dto.HiringManagerEmployeeId.HasValue &&
                !await _jobVacancyQueries.EmployeeExistsAsync(
                    dto.HiringManagerEmployeeId.Value,
                    cancellationToken))
            {
                return Result.Failure(
                    "Hiring manager employee not found.");
            }

            if (dto.RecruiterEmployeeId.HasValue &&
                !await _jobVacancyQueries.EmployeeExistsAsync(
                    dto.RecruiterEmployeeId.Value,
                    cancellationToken))
            {
                return Result.Failure(
                    "Recruiter employee not found.");
            }

            var oldValues = new
            {
                vacancy.Code,
                vacancy.TitleAr,
                vacancy.TitleEn,
                vacancy.DescriptionAr,
                vacancy.DescriptionEn,
                vacancy.Requirements,
                vacancy.DepartmentId,
                vacancy.PositionId,
                vacancy.EmploymentType,
                vacancy.NumberOfOpenings,
                vacancy.Location,
                vacancy.MinSalary,
                vacancy.MaxSalary,
                vacancy.HiringManagerEmployeeId,
                vacancy.RecruiterEmployeeId,
                vacancy.ExpiresOn,
                vacancy.Notes
            };

            vacancy.Code = code;

            if (!string.IsNullOrWhiteSpace(dto.TitleAr))
                vacancy.TitleAr = dto.TitleAr.Trim();

            if (!string.IsNullOrWhiteSpace(dto.TitleEn))
                vacancy.TitleEn = dto.TitleEn.Trim();

            if (dto.DescriptionAr is not null)
                vacancy.DescriptionAr =
                    NormalizeOptional(dto.DescriptionAr);

            if (dto.DescriptionEn is not null)
                vacancy.DescriptionEn =
                    NormalizeOptional(dto.DescriptionEn);

            if (dto.Requirements is not null)
                vacancy.Requirements =
                    NormalizeOptional(dto.Requirements);

            if (dto.DepartmentId.HasValue)
                vacancy.DepartmentId = dto.DepartmentId.Value;

            if (dto.PositionId.HasValue)
                vacancy.PositionId = dto.PositionId.Value;

            if (dto.EmploymentType.HasValue)
                vacancy.EmploymentType =
                    dto.EmploymentType.Value;

            if (dto.NumberOfOpenings.HasValue)
                vacancy.NumberOfOpenings =
                    dto.NumberOfOpenings.Value;

            if (dto.Location is not null)
                vacancy.Location =
                    NormalizeOptional(dto.Location);

            if (dto.MinSalary.HasValue)
                vacancy.MinSalary = dto.MinSalary;

            if (dto.MaxSalary.HasValue)
                vacancy.MaxSalary = dto.MaxSalary;

            if (dto.HiringManagerEmployeeId.HasValue)
                vacancy.HiringManagerEmployeeId =
                    dto.HiringManagerEmployeeId;

            if (dto.RecruiterEmployeeId.HasValue)
                vacancy.RecruiterEmployeeId =
                    dto.RecruiterEmployeeId;

            if (dto.ExpiresOn.HasValue)
                vacancy.ExpiresOn =
                    NormalizeUtc(dto.ExpiresOn);

            if (dto.Notes is not null)
                vacancy.Notes = NormalizeOptional(dto.Notes);

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                AuditActions.Update,
                nameof(JobVacancy),
                vacancy.Id.ToString(),
                oldValues,
                new
                {
                    vacancy.Code,
                    vacancy.TitleAr,
                    vacancy.TitleEn,
                    vacancy.DescriptionAr,
                    vacancy.DescriptionEn,
                    vacancy.Requirements,
                    vacancy.DepartmentId,
                    vacancy.PositionId,
                    vacancy.EmploymentType,
                    vacancy.NumberOfOpenings,
                    vacancy.Location,
                    vacancy.MinSalary,
                    vacancy.MaxSalary,
                    vacancy.HiringManagerEmployeeId,
                    vacancy.RecruiterEmployeeId,
                    vacancy.ExpiresOn,
                    vacancy.Notes
                },
                cancellationToken);

            return Result.Succeeded(
                "Job vacancy updated successfully.");
        }
        catch (Exception ex) when (
            IsSqlTriggerRejection(
                ex, OpeningsGuardTriggerErrorNumber))
        {
            _logger.LogWarning(
                ex,
                "Openings guard trigger rejected reduction " +
                "(SqlError {ErrorNumber}). " +
                "JobVacancyId={JobVacancyId}",
                OpeningsGuardTriggerErrorNumber,
                id);

            return Result.Failure(
                OpeningsBelowHiredMessage);
        }
        catch (Exception)
        {
            return Result.Failure(
                "An unexpected error occurred.");
        }
    }

    public async Task<Result> DeleteAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var vacancy =
                await _jobVacancyQueries.GetByIdAsync(
                    id,
                    cancellationToken);

            if (vacancy is null)
                return Result.Failure(
                    "Job vacancy not found.");

            if (vacancy.Status == VacancyStatus.Published ||
                vacancy.Status == VacancyStatus.OnHold)
            {
                return Result.Failure(
                    "Vacancy must be closed before deletion.");
            }

            var oldValues = new
            {
                vacancy.IsActive,
                vacancy.IsDeleted
            };

            vacancy.IsDeleted = true;
            vacancy.IsActive = false;

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                AuditActions.Delete,
                nameof(JobVacancy),
                vacancy.Id.ToString(),
                oldValues,
                new
                {
                    vacancy.IsActive,
                    vacancy.IsDeleted
                },
                cancellationToken);

            return Result.Succeeded(
                "Job vacancy deleted successfully.");
        }
        catch (Exception)
        {
            return Result.Failure(
                "An unexpected error occurred.");
        }
    }

    public async Task<Result> RestoreAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var vacancy =
                await _context.JobVacancies
                    .IgnoreQueryFilters()
                    .FirstOrDefaultAsync(
                        x => x.Id == id,
                        cancellationToken);

            if (vacancy is null)
                return Result.Failure(
                    "Job vacancy not found.");

            if (!vacancy.IsDeleted)
                return Result.Failure(
                    "Job vacancy is not deleted.");

            var oldValues = new
            {
                vacancy.IsActive,
                vacancy.IsDeleted
            };

            vacancy.IsDeleted = false;
            vacancy.IsActive = true;

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                AuditActions.Restore,
                nameof(JobVacancy),
                vacancy.Id.ToString(),
                oldValues,
                new
                {
                    vacancy.IsActive,
                    vacancy.IsDeleted
                },
                cancellationToken);

            return Result.Succeeded(
                "Job vacancy restored successfully.");
        }
        catch (Exception)
        {
            return Result.Failure(
                "An unexpected error occurred.");
        }
    }

    public async Task<Result> PublishAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var vacancy =
                await _jobVacancyQueries.GetByIdAsync(
                    id,
                    cancellationToken);

            if (vacancy is null)
                return Result.Failure(
                    "Job vacancy not found.");

            if (!IsValidTransition(
                    vacancy.Status,
                    VacancyStatus.Published))
            {
                return Result.Failure(
                    $"Invalid status transition from " +
                    $"{vacancy.Status} to " +
                    $"{VacancyStatus.Published}.");
            }

            var oldValues = new
            {
                vacancy.Status,
                vacancy.PublishedOn
            };

            vacancy.Status = VacancyStatus.Published;

            vacancy.PublishedOn ??= DateTime.UtcNow;

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                RecruitmentAuditActions.Publish,
                nameof(JobVacancy),
                vacancy.Id.ToString(),
                oldValues,
                new
                {
                    vacancy.Status,
                    vacancy.PublishedOn
                },
                cancellationToken);

            await NotifyVacancyTeamAsync(
                vacancy,
                "Job Vacancy Published",
                $"The job vacancy '{vacancy.TitleEn}' " +
                $"has been published.",
                cancellationToken);

            return Result.Succeeded(
                "Job vacancy published successfully.");
        }
        catch (Exception)
        {
            return Result.Failure(
                "An unexpected error occurred.");
        }
    }

    public async Task<Result> CloseAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var vacancy =
                await _jobVacancyQueries.GetByIdAsync(
                    id,
                    cancellationToken);

            if (vacancy is null)
                return Result.Failure(
                    "Job vacancy not found.");

            if (!IsValidTransition(
                    vacancy.Status,
                    VacancyStatus.Closed))
            {
                return Result.Failure(
                    $"Invalid status transition from " +
                    $"{vacancy.Status} to " +
                    $"{VacancyStatus.Closed}.");
            }

            var oldValues = new
            {
                vacancy.Status,
                vacancy.ClosedOn
            };

            vacancy.Status = VacancyStatus.Closed;
            vacancy.ClosedOn = DateTime.UtcNow;

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                RecruitmentAuditActions.Close,
                nameof(JobVacancy),
                vacancy.Id.ToString(),
                oldValues,
                new
                {
                    vacancy.Status,
                    vacancy.ClosedOn
                },
                cancellationToken);

            await NotifyVacancyTeamAsync(
                vacancy,
                "Job Vacancy Closed",
                $"The job vacancy '{vacancy.TitleEn}' " +
                $"has been closed.",
                cancellationToken);

            return Result.Succeeded(
                "Job vacancy closed successfully.");
        }
        catch (Exception)
        {
            return Result.Failure(
                "An unexpected error occurred.");
        }
    }

    // =========================================================
    // Helpers
    // =========================================================

    private static bool IsValidTransition(
        VacancyStatus from,
        VacancyStatus to)
    {
        return (from, to) switch
        {
            (VacancyStatus.Draft, VacancyStatus.Published)
                => true,
            (VacancyStatus.Draft, VacancyStatus.Cancelled)
                => true,
            (VacancyStatus.Published, VacancyStatus.OnHold)
                => true,
            (VacancyStatus.Published, VacancyStatus.Closed)
                => true,
            (VacancyStatus.OnHold, VacancyStatus.Published)
                => true,
            (VacancyStatus.OnHold, VacancyStatus.Closed)
                => true,
            (VacancyStatus.Closed, VacancyStatus.Published)
                => true,
            _ => false
        };
    }

    private static string? ValidateSalaryRange(
        decimal? minSalary,
        decimal? maxSalary,
        decimal? currentMinSalary = null,
        decimal? currentMaxSalary = null)
    {
        var effectiveMin = minSalary ?? currentMinSalary;
        var effectiveMax = maxSalary ?? currentMaxSalary;

        if (minSalary.HasValue && minSalary.Value <= 0)
            return "Minimum salary must be greater than zero.";

        if (maxSalary.HasValue && maxSalary.Value <= 0)
            return "Maximum salary must be greater than zero.";

        if (effectiveMin.HasValue &&
            effectiveMax.HasValue &&
            effectiveMin.Value > effectiveMax.Value)
        {
            return "Minimum salary cannot be greater than maximum salary.";
        }

        return null;
    }

    private static string? NormalizeOptional(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? null
            : value.Trim();
    }

    private static DateTime NormalizeUtc(DateTime value)
    {
        return value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(
                value,
                DateTimeKind.Utc)
        };
    }

    private static DateTime? NormalizeUtc(DateTime? value)
    {
        return value.HasValue
            ? NormalizeUtc(value.Value)
            : null;
    }

    private async Task NotifyVacancyTeamAsync(
        JobVacancy vacancy,
        string title,
        string message,
        CancellationToken cancellationToken)
    {
        try
        {
            var employeeIds =
                new[]
                {
                    vacancy.HiringManagerEmployeeId,
                    vacancy.RecruiterEmployeeId
                }
                .Where(x => x.HasValue)
                .Select(x => x!.Value)
                .Distinct()
                .ToList();

            if (employeeIds.Count == 0)
                return;

            var userIds =
                await _context.Employees
                    .AsNoTracking()
                    .Where(x =>
                        employeeIds.Contains(x.Id) &&
                        x.UserId != null)
                    .Select(x => x.UserId)
                    .Distinct()
                    .ToListAsync(cancellationToken);

            foreach (var userId in userIds)
            {
                await _notificationService.CreateAsync(
                    new CreateNotificationDto
                    {
                        RecipientUserId = userId!,
                        Title = title,
                        Message = message,
                        Type = NotificationType.Info,
                        Priority =
                            NotificationPriority.Normal,
                        Module = "Recruitment",
                        EntityType = nameof(JobVacancy),
                        EntityId = vacancy.Id
                    },
                    cancellationToken);
            }
        }
        catch
        {
            // Notification failure must not
            // affect the business operation.
        }
    }

    private static JobVacancyDto ToDto(JobVacancy vacancy)
    {
        return new JobVacancyDto
        {
            Id = vacancy.Id,
            Code = vacancy.Code,
            TitleAr = vacancy.TitleAr,
            TitleEn = vacancy.TitleEn,
            DescriptionAr = vacancy.DescriptionAr,
            DescriptionEn = vacancy.DescriptionEn,
            Requirements = vacancy.Requirements,
            DepartmentId = vacancy.DepartmentId,
            DepartmentName =
                vacancy.Department?.NameEn,
            PositionId = vacancy.PositionId,
            PositionName =
                vacancy.Position?.NameEn,
            EmploymentType = vacancy.EmploymentType,
            NumberOfOpenings = vacancy.NumberOfOpenings,
            Location = vacancy.Location,
            MinSalary = vacancy.MinSalary,
            MaxSalary = vacancy.MaxSalary,
            HiringManagerEmployeeId =
                vacancy.HiringManagerEmployeeId,
            RecruiterEmployeeId =
                vacancy.RecruiterEmployeeId,
            Status = vacancy.Status,
            PublishedOn = vacancy.PublishedOn,
            ClosedOn = vacancy.ClosedOn,
            ExpiresOn = vacancy.ExpiresOn,
            RejectionNotes = vacancy.RejectionNotes,
            Notes = vacancy.Notes,
            IsActive = vacancy.IsActive
        };
    }

    private static JobVacancyListDto ToListDto(
        JobVacancy vacancy)
    {
        return new JobVacancyListDto
        {
            Id = vacancy.Id,
            Code = vacancy.Code,
            TitleAr = vacancy.TitleAr,
            TitleEn = vacancy.TitleEn,
            Status = vacancy.Status,
            EmploymentType = vacancy.EmploymentType,
            NumberOfOpenings = vacancy.NumberOfOpenings,
            ExpiresOn = vacancy.ExpiresOn,
            DepartmentName =
                vacancy.Department?.NameEn,
            PositionName =
                vacancy.Position?.NameEn,
            IsActive = vacancy.IsActive
        };
    }
}
