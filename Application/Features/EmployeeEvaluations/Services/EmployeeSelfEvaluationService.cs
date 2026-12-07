using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.Interfaces;
using MicroERP.Application.Features.EmployeeEvaluations.Interfaces;
using MicroERP.Domin.Entities.EmployeeEvaluations;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.EmployeeEvaluations.Services;

public class EmployeeSelfEvaluationService : IEmployeeSelfEvaluationService
{
    private readonly IApplicationDbContext _context;
    private readonly IEvaluationCalculationService _evaluationCalculationService;
    private readonly IAuditService _auditService;
    private readonly IAttendancePerformanceQueries _attendancePerformanceQueries;
    private readonly ICurrentUserService _currentUser;

    public EmployeeSelfEvaluationService(
        IApplicationDbContext context,
        IEvaluationCalculationService evaluationCalculationService,
        IAuditService auditService,
        IAttendancePerformanceQueries attendancePerformanceQueries,
        ICurrentUserService currentUser)
    {
        _context = context;
        _evaluationCalculationService = evaluationCalculationService;
        _auditService = auditService;
        _attendancePerformanceQueries = attendancePerformanceQueries;
        _currentUser = currentUser;
    }


    // =========================================================
    // Get My Self-Evaluation for Period
    // =========================================================

    public async Task<Result<EmployeeEvaluationDto>> GetMySelfEvaluationAsync(
        int periodId,
        CancellationToken ct = default)
    {
        // =========================================================
        // Resolve Employee
        // =========================================================

        var employeeId =
            await ResolveEmployeeIdAsync(ct);

        if (employeeId == null)
        {
            return Result<EmployeeEvaluationDto>.Failure(
                "Employee profile not found for the current user.");
        }


        // =========================================================
        // Get Evaluation
        // =========================================================

        var evaluation =
            await _context.EmployeeEvaluations
                .AsNoTracking()
                .Include(x => x.Employee)
                    .ThenInclude(x => x.User)

                .Include(x => x.Employee)
                    .ThenInclude(x => x.Department)

                .Include(x => x.Evaluator)
                .Include(x => x.Period)
                .Include(x => x.Template)
                .Include(x => x.Items)
                    .ThenInclude(x => x.Criterion)
                .FirstOrDefaultAsync(
                    x =>
                        x.EmployeeId == employeeId &&
                        x.PeriodId == periodId,
                    ct);

        if (evaluation == null)
        {
            return Result<EmployeeEvaluationDto>.Failure(
                "Self-evaluation not found for the specified period.");
        }


        return Result<EmployeeEvaluationDto>.Succeeded(
            MapToDto(evaluation));
    }


    // =========================================================
    // Create Self-Evaluation
    // =========================================================

    public async Task<Result<EmployeeEvaluationDto>> CreateSelfEvaluationAsync(
        CreateEmployeeEvaluationDto dto,
        CancellationToken ct = default)
    {
        // =========================================================
        // Resolve Employee
        // =========================================================

        var employeeId =
            await ResolveEmployeeIdAsync(ct);

        if (employeeId == null)
        {
            return Result<EmployeeEvaluationDto>.Failure(
                "Employee profile not found for the current user.");
        }


        // =========================================================
        // Validation
        // =========================================================

        if (dto == null)
        {
            return Result<EmployeeEvaluationDto>.Failure(
                "Evaluation data is required.");
        }

        if (dto.Items == null || dto.Items.Count == 0)
        {
            return Result<EmployeeEvaluationDto>.Failure(
                "At least one evaluation item is required.");
        }


        // =========================================================
        // Evaluation Period
        // =========================================================

        var period =
            await _context.EvaluationPeriods
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    x => x.Id == dto.PeriodId,
                    ct);

        if (period == null)
        {
            return Result<EmployeeEvaluationDto>.Failure(
                "Evaluation period not found.");
        }

        if (period.Status != EvaluationPeriodStatus.Open)
        {
            return Result<EmployeeEvaluationDto>.Failure(
                "Evaluation period is not open.");
        }


        // =========================================================
        // Evaluation Template
        // =========================================================

        var template =
            await _context.EvaluationTemplates
                .AsNoTracking()
                .Include(x => x.Criteria)
                .FirstOrDefaultAsync(
                    x => x.Id == dto.TemplateId,
                    ct);

        if (template == null)
        {
            return Result<EmployeeEvaluationDto>.Failure(
                "Evaluation template not found.");
        }

        if (!template.IsActive)
        {
            return Result<EmployeeEvaluationDto>.Failure(
                "Evaluation template is not active.");
        }

        if (template.Criteria.Count == 0)
        {
            return Result<EmployeeEvaluationDto>.Failure(
                "Evaluation template has no criteria.");
        }


        // =========================================================
        // Duplicate Self-Evaluation
        // =========================================================

        var evaluationExists =
            await _context.EmployeeEvaluations
                .AnyAsync(
                    x =>
                        x.EmployeeId == employeeId &&
                        x.PeriodId == dto.PeriodId,
                    ct);

        if (evaluationExists)
        {
            return Result<EmployeeEvaluationDto>.Failure(
                "A self-evaluation already exists for this period.");
        }


        // =========================================================
        // Template Criteria
        // =========================================================

        var templateCriteria =
            template.Criteria
                .ToDictionary(x => x.Id);


        // =========================================================
        // Validate Duplicate Criteria
        // =========================================================

        var criterionIds =
            dto.Items
                .Select(x => x.CriterionId)
                .ToList();

        if (criterionIds.Count != criterionIds.Distinct().Count())
        {
            return Result<EmployeeEvaluationDto>.Failure(
                "A criterion cannot be added more than once.");
        }


        // =========================================================
        // Validate Criteria Belong To Template
        // =========================================================

        var invalidCriterion =
            dto.Items
                .FirstOrDefault(
                    x => !templateCriteria.ContainsKey(x.CriterionId));

        if (invalidCriterion != null)
        {
            return Result<EmployeeEvaluationDto>.Failure(
                $"Criterion {invalidCriterion.CriterionId} does not belong to the selected template.");
        }


        // =========================================================
        // Create Evaluation
        // =========================================================

        var evaluation =
            new EmployeeEvaluation
            {
                EmployeeId = employeeId.Value,

                EvaluatorId = _currentUser.UserId!,

                PeriodId = dto.PeriodId,

                TemplateId = dto.TemplateId,

                TotalScore = 0,

                FinalRate = FinalRate.Poor,

                Status = EmployeeEvaluationStatus.Draft
            };


        // =========================================================
        // Create Manual Criteria Items
        // =========================================================

        foreach (var itemDto in dto.Items)
        {
            var criterion =
                templateCriteria[itemDto.CriterionId];


            if (criterion.Source ==
                EvaluationCriterionSource.AttendancePerformance)
            {
                return Result<EmployeeEvaluationDto>.Failure(
                    $"Criterion '{criterion.Name}' is calculated automatically and its score cannot be entered manually.");
            }


            if (itemDto.Score < 0)
            {
                return Result<EmployeeEvaluationDto>.Failure(
                    $"Score for criterion '{criterion.Name}' cannot be negative.");
            }

            if (itemDto.Score > criterion.MaxScore)
            {
                return Result<EmployeeEvaluationDto>.Failure(
                    $"Score for criterion '{criterion.Name}' cannot exceed {criterion.MaxScore}.");
            }

            evaluation.Items.Add(
                new EmployeeEvaluationItem
                {
                    CriterionId = criterion.Id,
                    Score = itemDto.Score,
                    Notes = GetEvaluationMessage(criterion.Name, itemDto.Score)
                });
        }


        // =========================================================
        // Attendance Performance Criteria
        // =========================================================

        var attendanceCriteria =
            template.Criteria
                .Where(x =>
                    x.Source ==
                    EvaluationCriterionSource.AttendancePerformance)
                .ToList();

        if (attendanceCriteria.Count > 0)
        {
            var year = period.StartDate.Year;
            var month = period.StartDate.Month;

            var attendanceResult =
                await _attendancePerformanceQueries
                    .GetByEmployeeAndMonthAsync(
                        employeeId.Value,
                        year,
                        month,
                        ct);

            if (!attendanceResult.Success)
            {
                return Result<EmployeeEvaluationDto>.Failure(
                    attendanceResult.Message
                    ?? "Attendance performance not found.");
            }

            if (attendanceResult.Data == null)
            {
                return Result<EmployeeEvaluationDto>.Failure(
                    "Attendance performance data not found.");
            }

            var attendanceScore =
                attendanceResult.Data.AttendanceScore;

            foreach (var criterion in attendanceCriteria)
            {
                if (attendanceScore < 0)
                {
                    return Result<EmployeeEvaluationDto>.Failure(
                        $"Attendance score for criterion '{criterion.Name}' cannot be negative.");
                }

                if (attendanceScore > criterion.MaxScore)
                {
                    return Result<EmployeeEvaluationDto>.Failure(
                        $"Attendance score for criterion '{criterion.Name}' cannot exceed {criterion.MaxScore}.");
                }

                evaluation.Items.Add(
                    new EmployeeEvaluationItem
                    {
                        CriterionId = criterion.Id,
                        Score = attendanceScore,
                        Notes = GetEvaluationMessage(criterion.Name, attendanceScore)
                    });
            }
        }


        // =========================================================
        // Save
        // =========================================================

        _context.EmployeeEvaluations.Add(evaluation);

        await _context.SaveChangesAsync(ct);


        // =========================================================
        // Audit
        // =========================================================

        var newValues = new
        {
            evaluation.EmployeeId,
            evaluation.EvaluatorId,
            evaluation.PeriodId,
            evaluation.TemplateId,
            evaluation.Status,

            Items = evaluation.Items
                .Select(x => new
                {
                    x.CriterionId,
                    x.Score,
                    x.Notes
                })
                .ToList()
        };


        await _auditService.LogAsync(
            "Create",
            "EmployeeEvaluation",
            evaluation.Id.ToString(),
            null,
            newValues);


        // =========================================================
        // Reload
        // =========================================================

        var result =
            await _context.EmployeeEvaluations
                .AsNoTracking()
                .Include(x => x.Employee)
                    .ThenInclude(x => x.User)

                .Include(x => x.Employee)
                    .ThenInclude(x => x.Department)

                .Include(x => x.Evaluator)
                .Include(x => x.Period)
                .Include(x => x.Template)
                .Include(x => x.Items)
                    .ThenInclude(x => x.Criterion)
                .FirstAsync(
                    x => x.Id == evaluation.Id,
                    ct);


        return Result<EmployeeEvaluationDto>.Succeeded(
            MapToDto(result));
    }


    // =========================================================
    // Update Self-Evaluation
    // =========================================================

    public async Task<Result<EmployeeEvaluationDto>> UpdateSelfEvaluationAsync(
        int id,
        UpdateEmployeeEvaluationDto dto,
        CancellationToken ct = default)
    {
        // =========================================================
        // Resolve Employee
        // =========================================================

        var employeeId =
            await ResolveEmployeeIdAsync(ct);

        if (employeeId == null)
        {
            return Result<EmployeeEvaluationDto>.Failure(
                "Employee profile not found for the current user.");
        }


        // =========================================================
        // Validation
        // =========================================================

        if (dto == null)
        {
            return Result<EmployeeEvaluationDto>.Failure(
                "Evaluation data is required.");
        }

        if (dto.Items == null || dto.Items.Count == 0)
        {
            return Result<EmployeeEvaluationDto>.Failure(
                "At least one evaluation item is required.");
        }


        // =========================================================
        // Get Evaluation
        // =========================================================

        var evaluation =
            await _context.EmployeeEvaluations
                .Include(x => x.Items)
                .Include(x => x.Period)
                .Include(x => x.Template)
                    .ThenInclude(x => x.Criteria)
                .FirstOrDefaultAsync(
                    x => x.Id == id,
                    ct);

        if (evaluation == null)
        {
            return Result<EmployeeEvaluationDto>.Failure(
                "Self-evaluation not found.");
        }


        // =========================================================
        // Ownership
        // =========================================================

        if (evaluation.EmployeeId != employeeId)
        {
            return Result<EmployeeEvaluationDto>.Failure(
                "You are not allowed to modify this self-evaluation.");
        }


        // =========================================================
        // Validate Status
        // =========================================================

        if (evaluation.Status == EmployeeEvaluationStatus.Submitted)
        {
            return Result<EmployeeEvaluationDto>.Failure(
                "Submitted self-evaluation cannot be modified.");
        }

        if (evaluation.Status == EmployeeEvaluationStatus.Approved)
        {
            return Result<EmployeeEvaluationDto>.Failure(
                "Approved self-evaluation cannot be modified.");
        }


        // =========================================================
        // Validate Period
        // =========================================================

        if (evaluation.Period == null)
        {
            return Result<EmployeeEvaluationDto>.Failure(
                "Evaluation period not found.");
        }

        if (evaluation.Period.Status != EvaluationPeriodStatus.Open)
        {
            return Result<EmployeeEvaluationDto>.Failure(
                "Evaluation period is not open.");
        }


        // =========================================================
        // Validate Template
        // =========================================================

        if (evaluation.Template == null)
        {
            return Result<EmployeeEvaluationDto>.Failure(
                "Evaluation template not found.");
        }

        var templateCriteria =
            evaluation.Template.Criteria
                .ToDictionary(x => x.Id);


        // =========================================================
        // Duplicate Criteria In Request
        // =========================================================

        var criterionIds =
            dto.Items
                .Select(x => x.CriterionId)
                .ToList();

        if (criterionIds.Count != criterionIds.Distinct().Count())
        {
            return Result<EmployeeEvaluationDto>.Failure(
                "A criterion cannot be updated more than once.");
        }


        // =========================================================
        // Validate Criteria
        // =========================================================

        foreach (var itemDto in dto.Items)
        {
            if (!templateCriteria.TryGetValue(
                    itemDto.CriterionId,
                    out var criterion))
            {
                return Result<EmployeeEvaluationDto>.Failure(
                    $"Criterion {itemDto.CriterionId} does not belong to the evaluation template.");
            }

            if (criterion.Source ==
                EvaluationCriterionSource.AttendancePerformance)
            {
                return Result<EmployeeEvaluationDto>.Failure(
                    $"Criterion '{criterion.Name}' is calculated automatically and cannot be modified manually.");
            }

            if (itemDto.Score < 0)
            {
                return Result<EmployeeEvaluationDto>.Failure(
                    $"Score for criterion '{criterion.Name}' cannot be negative.");
            }

            if (itemDto.Score > criterion.MaxScore)
            {
                return Result<EmployeeEvaluationDto>.Failure(
                    $"Score for criterion '{criterion.Name}' cannot exceed {criterion.MaxScore}.");
            }
        }


        // =========================================================
        // Old Values
        // =========================================================

        var oldValues = new
        {
            evaluation.Status,

            Items = evaluation.Items
                .OrderBy(x => x.CriterionId)
                .Select(x => new
                {
                    x.CriterionId,
                    CriterionName =
                        x.Criterion?.Name,
                    x.Score,
                    x.Notes
                })
                .ToList()
        };


        // =========================================================
        // Partial Update
        // =========================================================

        foreach (var itemDto in dto.Items)
        {
            var item =
                evaluation.Items
                    .FirstOrDefault(
                        x => x.CriterionId == itemDto.CriterionId);

            if (item == null)
            {
                return Result<EmployeeEvaluationDto>.Failure(
                    $"Evaluation item for criterion {itemDto.CriterionId} was not found.");
            }

            item.Score = itemDto.Score;

            item.Notes =
               GetEvaluationMessage(item.Criterion.Name, itemDto.Score);
        }


        // =========================================================
        // Save
        // =========================================================

        await _context.SaveChangesAsync(ct);


        // =========================================================
        // New Values
        // =========================================================

        var newValues = new
        {
            evaluation.Status,

            Items = evaluation.Items
                .OrderBy(x => x.CriterionId)
                .Select(x => new
                {
                    x.CriterionId,
                    CriterionName =
                        x.Criterion?.Name,
                    x.Score,
                    x.Notes
                })
                .ToList()
        };


        // =========================================================
        // Audit
        // =========================================================

        await _auditService.LogAsync(
            "Update",
            "EmployeeEvaluation",
            evaluation.Id.ToString(),
            oldValues,
            newValues);


        // =========================================================
        // Reload
        // =========================================================

        var result =
            await _context.EmployeeEvaluations
                .AsNoTracking()
                .Include(x => x.Employee)
                    .ThenInclude(x => x.User)

                .Include(x => x.Employee)
                    .ThenInclude(x => x.Department)

                .Include(x => x.Evaluator)
                .Include(x => x.Period)
                .Include(x => x.Template)
                .Include(x => x.Items)
                    .ThenInclude(x => x.Criterion)
                .FirstAsync(
                    x => x.Id == id,
                    ct);


        return Result<EmployeeEvaluationDto>.Succeeded(
            MapToDto(result));
    }


    // =========================================================
    // Submit Self-Evaluation
    // =========================================================

    public async Task<Result<bool>> SubmitSelfEvaluationAsync(
        int id,
        CancellationToken ct = default)
    {
        // =========================================================
        // Resolve Employee
        // =========================================================

        var employeeId =
            await ResolveEmployeeIdAsync(ct);

        if (employeeId == null)
        {
            return Result<bool>.Failure(
                "Employee profile not found for the current user.");
        }


        // =========================================================
        // Get Evaluation
        // =========================================================

        var evaluation =
            await _context.EmployeeEvaluations
                .Include(x => x.Items)
                    .ThenInclude(x => x.Criterion)
                .Include(x => x.Period)
                .Include(x => x.Template)
                    .ThenInclude(x => x.Criteria)
                .FirstOrDefaultAsync(
                    x => x.Id == id,
                    ct);

        if (evaluation == null)
        {
            return Result<bool>.Failure(
                "Self-evaluation not found.");
        }


        // =========================================================
        // Ownership
        // =========================================================

        if (evaluation.EmployeeId != employeeId)
        {
            return Result<bool>.Failure(
                "You are not allowed to submit this self-evaluation.");
        }


        // =========================================================
        // Validate Status
        // =========================================================

        if (evaluation.Status != EmployeeEvaluationStatus.Draft &&
            evaluation.Status != EmployeeEvaluationStatus.InProgress &&
            evaluation.Status != EmployeeEvaluationStatus.Rejected)
        {
            return Result<bool>.Failure(
                "Only draft, in-progress, or rejected self-evaluations can be submitted.");
        }


        // =========================================================
        // Validate Period
        // =========================================================

        if (evaluation.Period == null)
        {
            return Result<bool>.Failure(
                "Evaluation period not found.");
        }

        if (evaluation.Period.Status != EvaluationPeriodStatus.Open)
        {
            return Result<bool>.Failure(
                "Evaluation period is not open.");
        }


        // =========================================================
        // Validate All Criteria
        // =========================================================

        var criteria =
            evaluation.Template?
                .Criteria;

        if (criteria == null || criteria.Count == 0)
        {
            return Result<bool>.Failure(
                "Evaluation template has no criteria.");
        }

        var criterionIds =
            criteria
                .Select(x => x.Id)
                .ToHashSet();

        var evaluationCriterionIds =
            evaluation.Items
                .Select(x => x.CriterionId)
                .ToHashSet();

        var missingCriteria =
            criterionIds
                .Except(evaluationCriterionIds)
                .ToList();

        if (missingCriteria.Count > 0)
        {
            return Result<bool>.Failure(
                "All evaluation criteria must be completed before submission.");
        }


        // =========================================================
        // Validate Scores
        // =========================================================

        foreach (var item in evaluation.Items)
        {
            if (item.Score < 0)
            {
                return Result<bool>.Failure(
                    $"Score for criterion '{item.Criterion.Name}' cannot be negative.");
            }

            if (item.Score > item.Criterion.MaxScore)
            {
                return Result<bool>.Failure(
                    $"Score for criterion '{item.Criterion.Name}' cannot exceed {item.Criterion.MaxScore}.");
            }
        }


        // =========================================================
        // Calculate Total Score
        // =========================================================

        var itemDtos =
            evaluation.Items
                .Select(x => new EmployeeEvaluationItemDto
                {
                    Id = x.Id,
                    CriterionId = x.CriterionId,
                    CriterionName = x.Criterion.Name,
                    MaxScore = x.Criterion.MaxScore,
                    Weight = x.Criterion.Weight,
                    Score = x.Score,
                    Notes = x.Notes
                })
                .ToList();

        var totalScore =
            _evaluationCalculationService
                .CalculateTotalScore(itemDtos);


        // =========================================================
        // Calculate Final Rate
        // =========================================================

        var finalRate =
            _evaluationCalculationService
                .CalculateFinalRate(totalScore);


        // =========================================================
        // Old Values
        // =========================================================

        var oldValues = new
        {
            evaluation.Status,
            evaluation.TotalScore,
            evaluation.FinalRate
        };


        // =========================================================
        // Submit
        // =========================================================

        evaluation.TotalScore = totalScore;

        evaluation.FinalRate = finalRate;

        evaluation.Status =
            EmployeeEvaluationStatus.Submitted;


        // =========================================================
        // Clear Previous Rejection
        // =========================================================

        evaluation.RejectedBy = null;
        evaluation.RejectedOn = null;
        evaluation.RejectionReason = null;


        // =========================================================
        // Save
        // =========================================================

        await _context.SaveChangesAsync(ct);


        // =========================================================
        // Audit
        // =========================================================

        var newValues = new
        {
            evaluation.Status,
            evaluation.TotalScore,
            evaluation.FinalRate
        };


        await _auditService.LogAsync(
            "Submit",
            "EmployeeEvaluation",
            evaluation.Id.ToString(),
            oldValues,
            newValues);


        return Result<bool>.Succeeded(
            true,
            "Self-evaluation submitted successfully.");
    }


    // =========================================================
    // Private Helpers
    // =========================================================

    private async Task<int?> ResolveEmployeeIdAsync(
        CancellationToken ct)
    {
        var userId = _currentUser.UserId;

        if (string.IsNullOrWhiteSpace(userId))
        {
            return null;
        }

        var employee =
            await _context.Employees
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    x => x.UserId == userId,
                    ct);

        return employee?.Id;
    }


    private static EmployeeEvaluationDto MapToDto(
        EmployeeEvaluation evaluation)
    {
        return new EmployeeEvaluationDto
        {
            Id = evaluation.Id,
            EmployeeId = evaluation.EmployeeId,
            EmployeeName = evaluation.Employee.User.FullName,
            DepartmentName = evaluation.Employee.Department.NameEn,
            EvaluatorName = evaluation.Evaluator.FullName,
            PeriodId = evaluation.PeriodId,
            PeriodName = evaluation.Period.Name,
            Year = evaluation.Period.StartDate.Year,
            Month = evaluation.Period.StartDate.Month,
            TemplateId = evaluation.TemplateId,
            TemplateName = evaluation.Template.Name,
            TotalScore = evaluation.TotalScore,
            FinalRate = evaluation.FinalRate,
            Status = evaluation.Status,
            RejectedByName = null,
            RejectedOn = evaluation.RejectedOn,
            RejectionReason = evaluation.RejectionReason,
            ApprovedByName = null,
            ApprovedOn = evaluation.ApprovedOn,
            Items = evaluation.Items
                .OrderBy(x => x.Criterion.SortOrder)
                .Select(x => new EmployeeEvaluationItemDto
                {
                    Id = x.Id,
                    CriterionId = x.CriterionId,
                    CriterionName = x.Criterion.Name,
                    MaxScore = x.Criterion.MaxScore,
                    Weight = x.Criterion.Weight,
                    Score = x.Score,
                    WeightedScore =
                        x.Criterion.MaxScore == 0
                            ? 0
                            : (x.Score / x.Criterion.MaxScore)
                              * x.Criterion.Weight,
                    Notes = x.Notes
                })
                .ToList()
        };
    }


    private static string GetEvaluationMessage(
        string criterionName,
        decimal score)
    {
        if (score < 0 || score > 100)
            throw new ArgumentOutOfRangeException(
                nameof(score),
                "Score must be between 0 and 100.");

        var quality = score switch
        {
            < 60 => "Poor",
            < 70 => "Acceptable",
            < 80 => "Good",
            < 90 => "Very good",
            _ => "Excellent"
        };

        return $"{quality} {criterionName}.";
    }
}
