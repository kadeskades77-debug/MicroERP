namespace MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto.Overview
{
    // =========================================================
    // Period Comparison Response (Overview Group 4)
    // Approved shape (PC-Q1 Option A + technical decisions
    // T1/T2 + route/DTO decisions R1-R4, 2026-11-22):
    //   - top level: currentPeriod / previousPeriod metadata
    //     objects + one templates[] entry per TemplateId (the
    //     UNION of both periods' templates, ordered by TemplateId
    //     ascending, exactly one entry per id - R3);
    //   - top-level period metadata carries ONLY label + startDate
    //     (R2/R4); startDate is the period start date formatted
    //     YYYY-MM-DD; label follows server culture (Trend
    //     BuildTrendPeriodLabel / GetMonthName behaviour);
    //   - previousPeriod is null at the top level when no eligible
    //     previous period exists (PC-Q2 - a success response, never
    //     a failure);
    //   - each template entry nests currentPeriod { average,
    //     count }, previousPeriod { average, count } and
    //     comparison { deltaPoints, deltaPercent } (Option B
    //     nested structure, T1/T2). Template-level period objects
    //     contain ONLY average and count - label/startDate are
    //     NEVER duplicated inside them (R2);
    //   - a side whose template is absent (or a null previous
    //     period) is null for that whole nested object; a template
    //     not present in BOTH periods gets comparison = null (R3 /
    //     PC-Q4 - no deltas, no improvement/decline assessment);
    //   - R1: NO previousCount property exists anywhere in this
    //     graph. The approved "PreviousCount = CurrentCount"
    //     fallback (T4) is presentation-only - the frontend MAY
    //     display currentPeriod.count when previousPeriod is null;
    //   - counts are counts of Approved evaluation records (C);
    //     averages are equal-weight means of already-rounded
    //     per-employee means, 2 dp (2026-11-21 rounding rule);
    //     empty side -> null (never a fabricated 0, Q6.5) while a
    //     truthful computed 0 stays 0;
    //   - deltaPoints = current average - previous average
    //     (Current - Previous, T3); deltaPercent uses the same
    //     numerator over the previous average and is null when
    //     that average is null or 0 (never divide by zero; the
    //     decimal math can never yield NaN/Infinity).
    // JSON: camelCase property names come from the Program.cs
    // serializer configuration - C# properties stay PascalCase.
    // =========================================================

    public class PeriodComparisonDto
    {
        public PeriodComparisonPeriodDto CurrentPeriod { get; set; } = null!;

        public PeriodComparisonPeriodDto? PreviousPeriod { get; set; }

        public List<PeriodComparisonTemplateDto> Templates { get; set; }
            = new List<PeriodComparisonTemplateDto>();
    }

    // =========================================================
    // Top-level period metadata - ONLY label + startDate (R2/R4).
    // =========================================================

    public class PeriodComparisonPeriodDto
    {
        public string Label { get; set; } = null!;

        public string StartDate { get; set; } = null!;
    }

    // =========================================================
    // Per-template entry - one row per TemplateId (union of both
    // periods, TemplateId ascending). TemplateName comes from ONE
    // IgnoreQueryFilters EvaluationTemplates lookup: a soft-
    // deleted template keeps its ORIGINAL name with
    // TemplateIsDeleted = true (Overview Summary E4/PV9
    // behaviour); an unresolvable id yields null name and
    // TemplateIsDeleted = false.
    // =========================================================

    public class PeriodComparisonTemplateDto
    {
        public int TemplateId { get; set; }

        public string? TemplateName { get; set; }

        public bool TemplateIsDeleted { get; set; }

        public PeriodComparisonTemplatePeriodDto? CurrentPeriod { get; set; }

        public PeriodComparisonTemplatePeriodDto? PreviousPeriod { get; set; }

        public PeriodComparisonDeltaDto? Comparison { get; set; }
    }

    // =========================================================
    // Template-level side - ONLY average + count (R2: no label /
    // startDate duplication). Average is null exactly when the
    // side object itself is null (a side with rows always has a
    // computed average); Count = approved evaluation records.
    // =========================================================

    public class PeriodComparisonTemplatePeriodDto
    {
        public decimal? Average { get; set; }

        public int Count { get; set; }
    }

    // =========================================================
    // Per-template comparison - null for non-shared templates and
    // whenever no previous period exists (R3 / PC-Q2 / PC-Q4).
    // Both values are null when the previous average is null;
    // DeltaPercent alone is null when the previous average is 0.
    // =========================================================

    public class PeriodComparisonDeltaDto
    {
        public decimal? DeltaPoints { get; set; }

        public decimal? DeltaPercent { get; set; }
    }
}
