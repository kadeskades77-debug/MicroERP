using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto.Overview
{
    // =========================================================
    // Trend Point (Overview Group 4 - Phase B + P5 Option A)
    // One flat point per (bucket, TemplateId) cell across every
    // in-scope bucket x every series (template) present in scope;
    // the client groups by TemplateId into one series per
    // template (D6/Q6.4) - the server never blends templates.
    // Month = bucket start month derived from
    // EvaluationPeriod.StartDate; AverageScore = equal-weight
    // mean of per-employee within-cell means, 2 dp (Q5/R6), and
    // is null exactly when the cell holds no evaluations (P5
    // Option A - never a fabricated 0; a truthful computed 0
    // stays 0); EvaluatedCount = number of Approved ROWS in the
    // cell (0 for a no-data cell; Q5 count metric - coordinator
    // decision, not distinct employees); FinalRate is derived
    // from a non-null cell AverageScore via
    // IEvaluationCalculationService.CalculateFinalRate and is
    // null exactly when AverageScore is null. TemplateName is
    // inlined per point (no separate catalog) and is null ONLY
    // when the template id cannot be resolved at all, with
    // TemplateIsDeleted then false (E4).
    // =========================================================

    public class TrendPointDto
    {
        public int Year { get; set; }

        public int Month { get; set; }

        public string PeriodLabel { get; set; } = null!;

        public int TemplateId { get; set; }

        public string? TemplateName { get; set; }

        public bool TemplateIsDeleted { get; set; }

        public decimal? AverageScore { get; set; }

        public int EvaluatedCount { get; set; }

        public FinalRate? FinalRate { get; set; }
    }
}
