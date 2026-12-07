using AutoMapper;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.Interfaces;
using MicroERP.Application.Features.EmployeeEvaluations.Interfaces;
using MicroERP.Application.Features.Notifications.DTOs;
using MicroERP.Application.Features.Notifications.Interfaces;
using MicroERP.Domin.Entities.EmployeeEvaluations;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.EmployeeEvaluations.Services;

public class EmployeeEvaluationService : IEmployeeEvaluationService
{
    private readonly IApplicationDbContext _context;
    private readonly IEvaluationCalculationService _evaluationCalculationService;
    private readonly IAuditService _auditService;
    private readonly IMapper _mapper;
    private readonly ICurrentUserService _currentUser;
    private readonly IAttendancePerformanceQueries _attendancePerformanceQueries;
    private readonly INotificationService _notificationService;
    public EmployeeEvaluationService(IApplicationDbContext context, IAuditService auditService, IMapper mapper, ICurrentUserService currentUser, IAttendancePerformanceQueries attendancePerformanceQueries, IEvaluationCalculationService evaluationCalculationService, INotificationService notificationService)
    {
        _context = context;
        _auditService = auditService;
        _mapper = mapper;
        _currentUser = currentUser;
        _attendancePerformanceQueries = attendancePerformanceQueries;
        _evaluationCalculationService = evaluationCalculationService;
        _notificationService = notificationService;
    }


    public async Task<Result<EmployeeEvaluationDto>> CreateAsync(
      CreateEmployeeEvaluationDto dto,
      CancellationToken ct = default)
    {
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
        // Current Evaluator
        // =========================================================

        var evaluatorId = _currentUser.UserId;

        if (string.IsNullOrWhiteSpace(evaluatorId))
        {
            return Result<EmployeeEvaluationDto>.Failure(
                "Authenticated evaluator not found.");
        }


        // =========================================================
        // Employee
        // =========================================================

        var employeeExists =
            await _context.Employees
                .AsNoTracking()
                .AnyAsync(
                    x => x.Id == dto.EmployeeId,
                    ct);

        if (!employeeExists)
        {
            return Result<EmployeeEvaluationDto>.Failure(
                "Employee not found.");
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
        // Duplicate Evaluation
        // =========================================================

        var evaluationExists =
            await _context.EmployeeEvaluations
                .AnyAsync(
                    x =>
                        x.EmployeeId == dto.EmployeeId &&
                        x.PeriodId == dto.PeriodId,
                    ct);

        if (evaluationExists)
        {
            return Result<EmployeeEvaluationDto>.Failure(
                "An evaluation already exists for this employee in this period.");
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
                EmployeeId = dto.EmployeeId,

                EvaluatorId = evaluatorId,

                PeriodId = dto.PeriodId,

                TemplateId = dto.TemplateId,

                TotalScore = 0,

                FinalRate = FinalRate.Poor,

                Status = EmployeeEvaluationStatus.Draft
            };


        // =========================================================
        // Create Manual Criteria
        // =========================================================

        foreach (var itemDto in dto.Items)
        {
            var criterion =
                templateCriteria[itemDto.CriterionId];


            // -----------------------------------------------------
            // Attendance Criterion
            // -----------------------------------------------------

            if (criterion.Source ==
                EvaluationCriterionSource.AttendancePerformance)
            {
                return Result<EmployeeEvaluationDto>.Failure(
                    $"Criterion '{criterion.Name}' is calculated automatically and its score cannot be entered manually.");
            }


            // -----------------------------------------------------
            // Manual Score Validation
            // -----------------------------------------------------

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


            // -----------------------------------------------------
            // Add Manual Item
            // -----------------------------------------------------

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
                        dto.EmployeeId,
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


        // =========================================================
        // Return
        // =========================================================

        return Result<EmployeeEvaluationDto>.Succeeded(
            _mapper.Map<EmployeeEvaluationDto>(result));
    }


    public async Task<Result<BulkCreateEmployeeEvaluationResultDto>> BulkCreateAsync(
      BulkCreateEmployeeEvaluationDto dto,
      CancellationToken ct = default)
    {
        // =========================================================
        // Validation
        // =========================================================

        if (dto == null)
        {
            return Result<BulkCreateEmployeeEvaluationResultDto>.Failure(
                "Bulk create data is required.");
        }

        if (dto.Employees == null || dto.Employees.Count == 0)
        {
            return Result<BulkCreateEmployeeEvaluationResultDto>.Failure(
                "At least one employee is required.");
        }


        // =========================================================
        // Current Evaluator
        // =========================================================

        var evaluatorId = _currentUser.UserId;

        if (string.IsNullOrWhiteSpace(evaluatorId))
        {
            return Result<BulkCreateEmployeeEvaluationResultDto>.Failure(
                "Authenticated evaluator not found.");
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
            return Result<BulkCreateEmployeeEvaluationResultDto>.Failure(
                "Evaluation period not found.");
        }

        if (period.Status != EvaluationPeriodStatus.Open)
        {
            return Result<BulkCreateEmployeeEvaluationResultDto>.Failure(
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
            return Result<BulkCreateEmployeeEvaluationResultDto>.Failure(
                "Evaluation template not found.");
        }

        if (!template.IsActive)
        {
            return Result<BulkCreateEmployeeEvaluationResultDto>.Failure(
                "Evaluation template is not active.");
        }

        if (template.Criteria.Count == 0)
        {
            return Result<BulkCreateEmployeeEvaluationResultDto>.Failure(
                "Evaluation template has no criteria.");
        }


        // =========================================================
        // Template Criteria (server-derived Manual set)
        // =========================================================

        var templateCriteria =
            template.Criteria
                .ToDictionary(x => x.Id);

        var manualCriteria =
            template.Criteria
                .Where(x =>
                    x.Source ==
                    EvaluationCriterionSource.Manual)
                .ToList();

        var attendanceCriteria =
            template.Criteria
                .Where(x =>
                    x.Source ==
                    EvaluationCriterionSource.AttendancePerformance)
                .ToList();


        // =========================================================
        // Selected Employees (distinct; first entry wins)
        // =========================================================

        var employeeEntries =
            dto.Employees
                .Where(x => x != null)
                .DistinctBy(x => x.EmployeeId)
                .ToList();

        if (employeeEntries.Count == 0)
        {
            return Result<BulkCreateEmployeeEvaluationResultDto>.Failure(
                "At least one employee is required.");
        }

        var distinctEmployeeIds =
            employeeEntries
                .Select(x => x.EmployeeId)
                .ToList();

        var employees =
            await _context.Employees
                .AsNoTracking()
                .Include(x => x.User)
                .Where(x => distinctEmployeeIds.Contains(x.Id))
                .ToListAsync(ct);

        var foundEmployeeIds =
            employees.Select(x => x.Id).ToHashSet();

        var employeesById =
            employees.ToDictionary(x => x.Id);


        // =========================================================
        // Check Existing Evaluations
        // =========================================================

        var existingEvaluationEmployeeIds =
            await _context.EmployeeEvaluations
                .AsNoTracking()
                .Where(x =>
                    x.PeriodId == dto.PeriodId &&
                    distinctEmployeeIds.Contains(x.EmployeeId))
                .Select(x => x.EmployeeId)
                .ToListAsync(ct);

        var existingEmployeeIdsSet =
            existingEvaluationEmployeeIds.ToHashSet();


        // =========================================================
        // Validate Submitted Manual Criterion Scores
        // The applicable Manual set is derived from the template on
        // the server; every submitted employee must match it exactly.
        // =========================================================

        foreach (var entry in employeeEntries)
        {
            var employeeName =
                foundEmployeeIds.Contains(entry.EmployeeId)
                    ? employeesById[entry.EmployeeId].User.FullName
                    : $"Employee #{entry.EmployeeId}";

            var submittedItems =
                entry.Items ?? new List<CreateEmployeeEvaluationItemDto>();

            var submittedCriterionIds =
                submittedItems
                    .Select(x => x.CriterionId)
                    .ToList();

            if (submittedCriterionIds.Count !=
                submittedCriterionIds.Distinct().Count())
            {
                return Result<BulkCreateEmployeeEvaluationResultDto>.Failure(
                    $"Employee '{employeeName}': a criterion cannot be added more than once.");
            }

            foreach (var itemDto in submittedItems)
            {
                if (!templateCriteria.TryGetValue(
                        itemDto.CriterionId,
                        out var criterion))
                {
                    return Result<BulkCreateEmployeeEvaluationResultDto>.Failure(
                        $"Employee '{employeeName}': criterion {itemDto.CriterionId} does not belong to the selected template.");
                }

                if (criterion.Source ==
                    EvaluationCriterionSource.AttendancePerformance)
                {
                    return Result<BulkCreateEmployeeEvaluationResultDto>.Failure(
                        $"Employee '{employeeName}': criterion '{criterion.Name}' is calculated automatically and its score cannot be entered manually.");
                }

                if (itemDto.Score < 0)
                {
                    return Result<BulkCreateEmployeeEvaluationResultDto>.Failure(
                        $"Employee '{employeeName}': score for criterion '{criterion.Name}' cannot be negative.");
                }

                if (itemDto.Score > criterion.MaxScore)
                {
                    return Result<BulkCreateEmployeeEvaluationResultDto>.Failure(
                        $"Employee '{employeeName}': score for criterion '{criterion.Name}' cannot exceed {criterion.MaxScore}.");
                }
            }

            var missingCriterion =
                manualCriteria
                    .FirstOrDefault(x =>
                        !submittedCriterionIds.Contains(x.Id));

            if (missingCriterion != null)
            {
                return Result<BulkCreateEmployeeEvaluationResultDto>.Failure(
                    $"Employee '{employeeName}': missing score for criterion '{missingCriterion.Name}'.");
            }
        }


        // =========================================================
        // Build Results
        // =========================================================

        var createdItems =
            new List<BulkCreateEmployeeEvaluationItemResultDto>();

        var skippedItems =
            new List<BulkCreateEmployeeEvaluationItemResultDto>();


        // =========================================================
        // Create Evaluations
        // =========================================================

        foreach (var entry in employeeEntries)
        {
            var employeeId = entry.EmployeeId;

            // --- Employee not found ---
            if (!foundEmployeeIds.Contains(employeeId))
            {
                skippedItems.Add(
                    new BulkCreateEmployeeEvaluationItemResultDto
                    {
                        EmployeeId = employeeId,
                        EmployeeName = $"Employee #{employeeId}",
                        Reason = "Employee not found."
                    });

                continue;
            }

            // --- Duplicate evaluation ---
            if (existingEmployeeIdsSet.Contains(employeeId))
            {
                var emp = employees.First(x => x.Id == employeeId);

                skippedItems.Add(
                    new BulkCreateEmployeeEvaluationItemResultDto
                    {
                        EmployeeId = employeeId,
                        EmployeeName = emp.User.FullName,
                        Reason = "An evaluation already exists for this employee in this period."
                    });

                continue;
            }

            // --- Create evaluation ---
            var evaluation =
                new EmployeeEvaluation
                {
                    EmployeeId = employeeId,
                    EvaluatorId = evaluatorId,
                    PeriodId = dto.PeriodId,
                    TemplateId = dto.TemplateId,
                    TotalScore = 0,
                    FinalRate = FinalRate.Poor,
                    Status = EmployeeEvaluationStatus.Draft
                };

            var empName =
                employees.First(x => x.Id == employeeId).User.FullName;


            // -----------------------------------------------------
            // Manual Criteria Items
            // (same persistence mechanism as the single-create flow)
            // -----------------------------------------------------

            var submittedItems =
                entry.Items ?? new List<CreateEmployeeEvaluationItemDto>();

            foreach (var itemDto in submittedItems)
            {
                var criterion =
                    templateCriteria[itemDto.CriterionId];

                evaluation.Items.Add(
                    new EmployeeEvaluationItem
                    {
                        CriterionId = criterion.Id,

                        Score = itemDto.Score,

                        Notes = GetEvaluationMessage(criterion.Name, itemDto.Score)
                    });
            }


            // -----------------------------------------------------
            // Attendance Performance Criteria (automatic)
            // (same server-side calculation as the single-create flow;
            //  never accepted from the request payload)
            // -----------------------------------------------------

            if (attendanceCriteria.Count > 0)
            {
                var year = period.StartDate.Year;
                var month = period.StartDate.Month;

                var attendanceResult =
                    await _attendancePerformanceQueries
                        .GetByEmployeeAndMonthAsync(
                            employeeId,
                            year,
                            month,
                            ct);

                if (!attendanceResult.Success)
                {
                    skippedItems.Add(
                        new BulkCreateEmployeeEvaluationItemResultDto
                        {
                            EmployeeId = employeeId,
                            EmployeeName = empName,
                            Reason = attendanceResult.Message
                                ?? "Attendance performance not found."
                        });

                    continue;
                }

                if (attendanceResult.Data == null)
                {
                    skippedItems.Add(
                        new BulkCreateEmployeeEvaluationItemResultDto
                        {
                            EmployeeId = employeeId,
                            EmployeeName = empName,
                            Reason = "Attendance performance data not found."
                        });

                    continue;
                }

                var attendanceScore =
                    attendanceResult.Data.AttendanceScore;

                var attendanceRejected = false;

                foreach (var criterion in attendanceCriteria)
                {
                    if (attendanceScore < 0)
                    {
                        skippedItems.Add(
                            new BulkCreateEmployeeEvaluationItemResultDto
                            {
                                EmployeeId = employeeId,
                                EmployeeName = empName,
                                Reason = $"Attendance score for criterion '{criterion.Name}' cannot be negative."
                            });

                        attendanceRejected = true;
                        break;
                    }

                    if (attendanceScore > criterion.MaxScore)
                    {
                        skippedItems.Add(
                            new BulkCreateEmployeeEvaluationItemResultDto
                            {
                                EmployeeId = employeeId,
                                EmployeeName = empName,
                                Reason = $"Attendance score for criterion '{criterion.Name}' cannot exceed {criterion.MaxScore}."
                            });

                        attendanceRejected = true;
                        break;
                    }
                }

                if (attendanceRejected)
                {
                    continue;
                }

                foreach (var criterion in attendanceCriteria)
                {
                    evaluation.Items.Add(
                        new EmployeeEvaluationItem
                        {
                            CriterionId = criterion.Id,

                            Score = attendanceScore,

                            Notes = GetEvaluationMessage(criterion.Name, attendanceScore)
                        });
                }
            }


            // -----------------------------------------------------
            // TotalScore / FinalRate (existing calculation rules)
            // -----------------------------------------------------

            var itemDtos =
                evaluation.Items
                    .Select(x => new EmployeeEvaluationItemDto
                    {
                        CriterionId = x.CriterionId,
                        CriterionName = templateCriteria[x.CriterionId].Name,
                        MaxScore = templateCriteria[x.CriterionId].MaxScore,
                        Weight = templateCriteria[x.CriterionId].Weight,
                        Score = x.Score,
                        Notes = x.Notes
                    })
                    .ToList();

            evaluation.TotalScore =
                _evaluationCalculationService
                    .CalculateTotalScore(itemDtos);

            evaluation.FinalRate =
                _evaluationCalculationService
                    .CalculateFinalRate(evaluation.TotalScore);


            // -----------------------------------------------------
            // Add evaluation (saved with the batch below)
            // -----------------------------------------------------

            _context.EmployeeEvaluations.Add(evaluation);

            createdItems.Add(
                new BulkCreateEmployeeEvaluationItemResultDto
                {
                    EmployeeId = employeeId,
                    EmployeeName = empName,
                    EvaluationId = null,
                    Reason = "Evaluation created."
                });
        }


        // =========================================================
        // Save
        // =========================================================

        if (createdItems.Count > 0)
        {
            await _context.SaveChangesAsync(ct);

            // --- Update evaluation IDs after save ---
            foreach (var item in createdItems)
            {
                var evaluation =
                    await _context.EmployeeEvaluations
                        .FirstOrDefaultAsync(x =>
                            x.EmployeeId == item.EmployeeId &&
                            x.PeriodId == dto.PeriodId &&
                            x.TemplateId == dto.TemplateId &&
                            x.EvaluatorId == evaluatorId,
                        ct);

                if (evaluation != null)
                {
                    item.EvaluationId = evaluation.Id;
                }
            }

            // --- Audit ---
            await _auditService.LogAsync(
                "BulkCreate",
                "EmployeeEvaluation",
                dto.PeriodId.ToString(),
                null,
                new
                {
                    dto.PeriodId,
                    dto.TemplateId,
                    CreatedCount = createdItems.Count,
                    SkippedCount = skippedItems.Count,
                    EmployeeIds = createdItems
                        .Select(x => x.EmployeeId)
                        .ToList()
                });
        }


        // =========================================================
        // Return
        // =========================================================

        var resultDto =
            new BulkCreateEmployeeEvaluationResultDto
            {
                PeriodId = dto.PeriodId,
                PeriodName = period.Name,
                TemplateId = dto.TemplateId,
                TemplateName = template.Name,
                TotalRequested = distinctEmployeeIds.Count,
                CreatedCount = createdItems.Count,
                SkippedCount = skippedItems.Count,
                Created = createdItems,
                Skipped = skippedItems
            };

        return Result<BulkCreateEmployeeEvaluationResultDto>.Succeeded(
            resultDto,
            $"{createdItems.Count} evaluation(s) created, {skippedItems.Count} skipped.");
    }


    public async Task<Result<EmployeeEvaluationDto>> UpdateAsync(
      int id,
      UpdateEmployeeEvaluationDto dto,
      CancellationToken ct = default)
    {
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
        // Current User
        // =========================================================

        var evaluatorId = _currentUser.UserId;

        if (string.IsNullOrWhiteSpace(evaluatorId))
        {
            return Result<EmployeeEvaluationDto>.Failure(
                "Authenticated evaluator not found.");
        }


        // =========================================================
        // Get Evaluation
        // =========================================================

        var evaluation =
            await _context.EmployeeEvaluations
                .Include(x => x.Items)
                .Include(x => x.Template)
                    .ThenInclude(x => x.Criteria)
                .FirstOrDefaultAsync(
                    x => x.Id == id,
                    ct);

        if (evaluation == null)
        {
            return Result<EmployeeEvaluationDto>.Failure(
                "Employee evaluation not found.");
        }


        // =========================================================
        // Ownership
        // =========================================================

        if (evaluation.EvaluatorId != evaluatorId)
        {
            return Result<EmployeeEvaluationDto>.Failure(
                "You are not allowed to modify this evaluation.");
        }


        // =========================================================
        // Validate Status
        // =========================================================

        if (evaluation.Status == EmployeeEvaluationStatus.Submitted)
        {
            return Result<EmployeeEvaluationDto>.Failure(
                "Submitted evaluation cannot be modified.");
        }

        if (evaluation.Status == EmployeeEvaluationStatus.Approved)
        {
            return Result<EmployeeEvaluationDto>.Failure(
                "Approved evaluation cannot be modified.");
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


            // -----------------------------------------------------
            // Attendance Performance Criterion
            // -----------------------------------------------------

            if (criterion.Source ==
                EvaluationCriterionSource.AttendancePerformance)
            {
                return Result<EmployeeEvaluationDto>.Failure(
                    $"Criterion '{criterion.Name}' is calculated automatically and cannot be modified manually.");
            }


            // -----------------------------------------------------
            // Score Validation
            // -----------------------------------------------------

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


            // -----------------------------------------------------
            // Update Score
            // -----------------------------------------------------

            item.Score =
                itemDto.Score;


            // -----------------------------------------------------
            // Update Notes
            // -----------------------------------------------------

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
                .Include(x => x.Evaluator)
                .Include(x => x.Period)
                .Include(x => x.Template)
                .Include(x => x.Items)
                    .ThenInclude(x => x.Criterion)
                .FirstAsync(
                    x => x.Id == id,
                    ct);


        // =========================================================
        // Return
        // =========================================================

        return Result<EmployeeEvaluationDto>.Succeeded(
            _mapper.Map<EmployeeEvaluationDto>(result));
    }

    public async Task<Result<bool>> SubmitAsync(int id,
     CancellationToken ct = default)
    {
        // =========================================================
        // Current User
        // =========================================================

        var userId = _currentUser.UserId;

        if (string.IsNullOrWhiteSpace(userId))
        {
            return Result<bool>.Failure(
                "Authenticated user not found.");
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
                "Employee evaluation not found.");
        }


        // =========================================================
        // Ownership
        // =========================================================

        if (evaluation.EvaluatorId != userId)
        {
            return Result<bool>.Failure(
                "You are not allowed to submit this evaluation.");
        }


        // =========================================================
        // Validate Status
        // =========================================================

        if (evaluation.Status != EmployeeEvaluationStatus.Draft &&
            evaluation.Status != EmployeeEvaluationStatus.InProgress &&
            evaluation.Status != EmployeeEvaluationStatus.Rejected)
        {
            return Result<bool>.Failure(
                "Only draft, in-progress, or rejected evaluations can be submitted.");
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

        evaluation.TotalScore =
            totalScore;

        evaluation.FinalRate =
            finalRate;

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


        // =========================================================
        // Notifications
        // =========================================================

        try
        {
            var employee = await _context.Employees
                .Include(x => x.User)
                .FirstOrDefaultAsync(
                    x => x.Id == evaluation.EmployeeId, ct);

            if (employee is not null)
            {
                await _notificationService.CreateAsync(
                    new CreateNotificationDto
                    {
                        RecipientUserId = employee.UserId,
                        Title = "Evaluation Submitted",
                        Message = $"Your evaluation for period \"{evaluation.Period.Name}\" has been submitted and is pending approval.",
                        Type = NotificationType.Info,
                        Priority = NotificationPriority.Normal,
                        Module = "Evaluation",
                        EntityType = "EmployeeEvaluation",
                        EntityId = evaluation.Id
                    }, ct);
            }
        }
        catch
        {
            // Notification failure must not affect the Evaluation operation.
        }


        // =========================================================
        // Return
        // =========================================================

        return Result<bool>.Succeeded(
            true,
            "Employee evaluation submitted successfully.");
    }

    public async Task<Result<bool>> ApproveAsync(int id,
      CancellationToken ct = default)
    {
        // =========================================================
        // Current User
        // =========================================================

        var userId = _currentUser.UserId;

        if (string.IsNullOrWhiteSpace(userId))
        {
            return Result<bool>.Failure(
                "Authenticated user not found.");
        }


        // =========================================================
        // Get Evaluation
        // =========================================================

        var evaluation =
            await _context.EmployeeEvaluations
                .Include(x => x.Period)
                .FirstOrDefaultAsync(
                    x => x.Id == id,
                    ct);

        if (evaluation == null)
        {
            return Result<bool>.Failure(
                "Employee evaluation not found.");
        }


        // =========================================================
        // Validate Status
        // =========================================================

        if (evaluation.Status != EmployeeEvaluationStatus.Submitted)
        {
            return Result<bool>.Failure(
                "Only submitted evaluations can be approved.");
        }


        // =========================================================
        // Old Values
        // =========================================================

        var oldValues = new
        {
            evaluation.Status,
            evaluation.ApprovedBy,
            evaluation.ApprovedOn,
            evaluation.RejectedBy,
            evaluation.RejectedOn,
            evaluation.RejectionReason
        };


        // =========================================================
        // Approve Evaluation
        // =========================================================

        evaluation.Status =
            EmployeeEvaluationStatus.Approved;

        evaluation.ApprovedBy =
            userId;

        evaluation.ApprovedOn =
            DateTime.UtcNow;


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
            evaluation.ApprovedBy,
            evaluation.ApprovedOn,
            evaluation.RejectedBy,
            evaluation.RejectedOn,
            evaluation.RejectionReason
        };


        await _auditService.LogAsync(
            "Approve",
            "EmployeeEvaluation",
            evaluation.Id.ToString(),
            oldValues,
            newValues);


        // =========================================================
        // Notifications
        // =========================================================

        try
        {
            var employee = await _context.Employees
                .Include(x => x.User)
                .FirstOrDefaultAsync(
                    x => x.Id == evaluation.EmployeeId, ct);

            if (employee is not null)
            {
                await _notificationService.CreateAsync(
                    new CreateNotificationDto
                    {
                        RecipientUserId = employee.UserId,
                        Title = "Evaluation Approved",
                        Message = $"Your evaluation for period \"{evaluation.Period!.Name}\" has been approved.",
                        Type = NotificationType.Success,
                        Priority = NotificationPriority.Normal,
                        Module = "Evaluation",
                        EntityType = "EmployeeEvaluation",
                        EntityId = evaluation.Id
                    }, ct);
            }
        }
        catch
        {
            // Notification failure must not affect the Evaluation operation.
        }


        // =========================================================
        // Return
        // =========================================================

        return Result<bool>.Succeeded(
            true,
            "Employee evaluation approved successfully.");
    }

    public async Task<Result<bool>> RejectAsync(int id,string? reason = null,
      CancellationToken ct = default)
    {
        // =========================================================
        // Current User
        // =========================================================

        var userId = _currentUser.UserId;

        if (string.IsNullOrWhiteSpace(userId))
        {
            return Result<bool>.Failure(
                "Authenticated user not found.");
        }


        // =========================================================
        // Validate Rejection Reason
        // =========================================================

        if (string.IsNullOrWhiteSpace(reason))
        {
            return Result<bool>.Failure(
                "Rejection reason is required.");
        }


        // =========================================================
        // Get Evaluation
        // =========================================================

        var evaluation =
            await _context.EmployeeEvaluations
                .Include(x => x.Period)
                .FirstOrDefaultAsync(
                    x => x.Id == id,
                    ct);

        if (evaluation == null)
        {
            return Result<bool>.Failure(
                "Employee evaluation not found.");
        }


        // =========================================================
        // Validate Status
        // =========================================================

        if (evaluation.Status != EmployeeEvaluationStatus.Submitted)
        {
            return Result<bool>.Failure(
                "Only submitted evaluations can be rejected.");
        }


        // =========================================================
        // Old Values
        // =========================================================

        var oldValues = new
        {
            evaluation.Status,
            evaluation.RejectedBy,
            evaluation.RejectedOn,
            evaluation.RejectionReason,
            evaluation.ApprovedBy,
            evaluation.ApprovedOn
        };


        // =========================================================
        // Reject Evaluation
        // =========================================================

        evaluation.Status =
            EmployeeEvaluationStatus.Rejected;

        evaluation.RejectedBy =
            userId;

        evaluation.RejectedOn =
            DateTime.UtcNow;

        evaluation.RejectionReason =
            reason.Trim();

        // Clear previous approval data
        evaluation.ApprovedBy = null;
        evaluation.ApprovedOn = null;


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
            evaluation.RejectedBy,
            evaluation.RejectedOn,
            evaluation.RejectionReason,
            evaluation.ApprovedBy,
            evaluation.ApprovedOn
        };


        await _auditService.LogAsync(
            "Reject",
            "EmployeeEvaluation",
            evaluation.Id.ToString(),
            oldValues,
            newValues);


        // =========================================================
        // Notifications
        // =========================================================

        try
        {
            var employee = await _context.Employees
                .Include(x => x.User)
                .FirstOrDefaultAsync(
                    x => x.Id == evaluation.EmployeeId, ct);

            if (employee is not null)
            {
                await _notificationService.CreateAsync(
                    new CreateNotificationDto
                    {
                        RecipientUserId = employee.UserId,
                        Title = "Evaluation Rejected",
                        Message = $"Your evaluation for period \"{evaluation.Period!.Name}\" has been rejected. Reason: {reason!.Trim()}",
                        Type = NotificationType.Warning,
                        Priority = NotificationPriority.Normal,
                        Module = "Evaluation",
                        EntityType = "EmployeeEvaluation",
                        EntityId = evaluation.Id
                    }, ct);
            }
        }
        catch
        {
            // Notification failure must not affect the Evaluation operation.
        }


        // =========================================================
        // Return
        // =========================================================

        return Result<bool>.Succeeded(
            true,
            "Employee evaluation rejected successfully.");
    }

    public async Task<Result<bool>> DeleteAsync(int id,
       CancellationToken ct = default)
    {
        // =========================================================
        // Current User
        // =========================================================

        var evaluatorId = _currentUser.UserId;

        if (string.IsNullOrWhiteSpace(evaluatorId))
        {
            return Result<bool>.Failure(
                "Authenticated evaluator not found.");
        }


        // =========================================================
        // Get Evaluation
        // =========================================================

        var evaluation =
            await _context.EmployeeEvaluations
                .FirstOrDefaultAsync(
                    x => x.Id == id,
                    ct);

        if (evaluation == null)
        {
            return Result<bool>.Failure(
                "Employee evaluation not found.");
        }


        // =========================================================
        // Ownership
        // =========================================================

        if (evaluation.EvaluatorId != evaluatorId)
        {
            return Result<bool>.Failure(
                "You are not allowed to delete this evaluation.");
        }


        // =========================================================
        // Validate Status
        // =========================================================

        if (evaluation.Status == EmployeeEvaluationStatus.Submitted)
        {
            return Result<bool>.Failure(
                "Submitted evaluation cannot be deleted.");
        }

        if (evaluation.Status == EmployeeEvaluationStatus.Approved)
        {
            return Result<bool>.Failure(
                "Approved evaluation cannot be deleted.");
        }


        // =========================================================
        // Old Values
        // =========================================================

        var oldValues = new
        {
            evaluation.EmployeeId,
            evaluation.EvaluatorId,
            evaluation.PeriodId,
            evaluation.TemplateId,
            evaluation.TotalScore,
            evaluation.FinalRate,
            evaluation.Status
        };


        // =========================================================
        // Soft Delete
        // =========================================================

        evaluation.IsDeleted = true;


        // =========================================================
        // Save
        // =========================================================

        await _context.SaveChangesAsync(ct);


        // =========================================================
        // Audit
        // =========================================================

        await _auditService.LogAsync(
            "Delete",
            "EmployeeEvaluation",
            evaluation.Id.ToString(),
            oldValues,
            new
            {
                IsDeleted = true
            });


        // =========================================================
        // Return
        // =========================================================
        return Result<bool>.Succeeded(
            true,
            "Employee evaluation has been deleted successfully.");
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
