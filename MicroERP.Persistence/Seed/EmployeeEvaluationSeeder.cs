using MicroERP.Application.Features.EmployeeEvaluations;
using MicroERP.Application.Features.EmployeeEvaluations.Interfaces;
using MicroERP.Domin.Entities.EmployeeEvaluations;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Persistence.Seed;

public static class EmployeeEvaluationSeeder
{
    public static async Task SeedAsync(
        ApplicationDbContext context,
        IEvaluationCalculationService evaluationCalculationService)
    {
        // =========================================================
        // Template
        // =========================================================

        var template =
            await context.EvaluationTemplates
                .Include(x => x.Criteria)
                .FirstOrDefaultAsync();

        if (template == null)
            return;

        if (!template.IsActive)
            return;

        if (template.Criteria == null ||
            template.Criteria.Count == 0)
            return;


        // =========================================================
        // Attendance Criterion
        // =========================================================

        var attendanceCriterion =
            template.Criteria
                .FirstOrDefault(x =>
                    x.Source ==
                    EvaluationCriterionSource.AttendancePerformance);

        if (attendanceCriterion == null)
            return;


        // =========================================================
        // Employees
        // =========================================================

        var employees =
            await context.Employees
                .AsNoTracking()
                .Select(x => x.Id)
                .ToListAsync();

        if (employees.Count == 0)
            return;


        // =========================================================
        // Evaluation Periods
        // =========================================================

        var periods =
            await context.EvaluationPeriods
                .AsNoTracking()
                .Where(x =>
                    x.StartDate.Day == 1&& x.Status== EvaluationPeriodStatus.Open)
                .OrderBy(x => x.StartDate)
                .ToListAsync();

        if (periods.Count == 0)
            return;


        // =========================================================
        // Attendance Performance
        // =========================================================

        var attendancePerformances =
            await context.AttendancePerformances
                .AsNoTracking()
                .ToListAsync();


        // =========================================================
        // Evaluator
        // =========================================================
        //
        // EvaluatorId هو string مربوط بالمستخدم.
        // نستخدم أول User موجود في النظام للسيدر.
        // =========================================================

        var evaluatorId =
            await context.Users
                .Select(x => x.Id)
                .FirstOrDefaultAsync();

        if (string.IsNullOrWhiteSpace(evaluatorId))
            return;


        // =========================================================
        // Existing Evaluations
        // =========================================================

        var existingEvaluations =
            await context.EmployeeEvaluations
                .AsNoTracking()
                .Select(x => new
                {
                    x.EmployeeId,
                    x.PeriodId
                })
                .ToListAsync();


        var existingKeys =
            existingEvaluations
                .Select(x =>
                    (x.EmployeeId, x.PeriodId))
                .ToHashSet();


        // =========================================================
        // Random
        // =========================================================

        var random =
            new Random();


        var evaluations =
            new List<EmployeeEvaluation>();


        var criteriaDictionary =
            template.Criteria.ToDictionary(x => x.Id);


        // =========================================================
        // Create Evaluations
        // =========================================================

        foreach (var period in periods)
        {
            var year =
                period.StartDate.Year;

            var month =
                period.StartDate.Month;


            foreach (var employeeId in employees)
            {
                // -------------------------------------------------
                // Prevent Duplicate
                // -------------------------------------------------

                if (existingKeys.Contains(
                    (employeeId, period.Id)))
                {
                    continue;
                }


                // -------------------------------------------------
                // Attendance Performance
                // -------------------------------------------------

                var attendance =
                    attendancePerformances
                        .FirstOrDefault(x =>
                            x.EmployeeId == employeeId &&
                            x.Year == year &&
                            x.Month == month);


                // -------------------------------------------------
                // If Attendance Performance does not exist
                // -------------------------------------------------

                if (attendance == null)
                    continue;


                // -------------------------------------------------
                // Evaluation
                // -------------------------------------------------

                var evaluation =
                    new EmployeeEvaluation
                    {
                        EmployeeId =
                            employeeId,

                        EvaluatorId =
                            evaluatorId,

                        PeriodId =
                            period.Id,

                        TemplateId =
                            template.Id,

                        TotalScore = 0,

                        FinalRate =
                            FinalRate.Poor,

                        Status =
                            EmployeeEvaluationStatus.Approved,

                        ApprovedBy =
                            evaluatorId,

                        ApprovedOn =
                            DateTime.UtcNow
                    };


                // -------------------------------------------------
                // Criteria
                // -------------------------------------------------

                foreach (var criterion in template.Criteria)
                {
                    decimal score;


                    // =============================================
                    // Attendance Criterion
                    // =============================================

                    if (criterion.Source ==
                        EvaluationCriterionSource.AttendancePerformance)
                    {
                        score =
                            attendance.AttendanceScore;
                    }


                    // =============================================
                    // Manual Criteria
                    // =============================================

                    else
                    {
                        score =
                            random.Next(
                                75,
                                101);
                    }


                    // =============================================
                    // Safety
                    // =============================================

                    if (score < 0)
                        score = 0;

                    if (score > criterion.MaxScore)
                        score = criterion.MaxScore;


                    // =============================================
                    // Add Item
                    // =============================================

                    evaluation.Items.Add(
                        new EmployeeEvaluationItem
                        {
                            CriterionId =
                                criterion.Id,

                            Score =
                                score,

                            Notes =
                                string.Empty
                        });
                }


                // -------------------------------------------------
                // Calculate Total Score
                // -------------------------------------------------

                var itemDtos =
                    evaluation.Items
                        .Select(item =>
                        {
                            criteriaDictionary.TryGetValue(
                                item.CriterionId,
                                out var criterion);

                            return new EmployeeEvaluationItemDto
                            {
                                CriterionId =
                                    item.CriterionId,
                                CriterionName =
                                    criterion?.Name ?? string.Empty,
                                MaxScore =
                                    criterion?.MaxScore ?? 0,
                                Weight =
                                    criterion?.Weight ?? 0,
                                Score =
                                    item.Score,
                                Notes =
                                    item.Notes
                            };
                        })
                        .ToList();

                evaluation.TotalScore =
                    evaluationCalculationService
                        .CalculateTotalScore(itemDtos);


                // -------------------------------------------------
                // Final Rate
                // -------------------------------------------------

                evaluation.FinalRate =
                    evaluationCalculationService
                        .CalculateFinalRate(
                            evaluation.TotalScore);


                evaluations.Add(
                    evaluation);

                existingKeys.Add(
                    (employeeId, period.Id));
            }
        }


        // =========================================================
        // Nothing To Add
        // =========================================================

        if (evaluations.Count == 0)
            return;


        // =========================================================
        // Save
        // =========================================================

        await context.EmployeeEvaluations
            .AddRangeAsync(evaluations);

        await context.SaveChangesAsync();
    }
}