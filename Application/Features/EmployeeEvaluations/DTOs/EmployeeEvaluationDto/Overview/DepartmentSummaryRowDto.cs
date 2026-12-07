using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto.Overview
{
    // =========================================================
    // Department Summary Row (Overview Group 3)
    // One row per {DepartmentId, TemplateId} pair - templates are
    // never blended (Q5). EvaluatedCount counts DISTINCT employees,
    // not evaluation rows. AverageScore is the equal-weight mean of
    // the per-employee means (rounded 2dp) and is null only when
    // the group holds no employee mean at all (Q6.5 - never a
    // numeric 0). FinalRate is DERIVED from AverageScore through
    // IEvaluationCalculationService.CalculateFinalRate and is null
    // exactly when AverageScore is null. EvaluationRowCount is
    // omitted (Coordinator decision). P5 Option A (2026-11-19):
    // a department with zero in-scope evaluations is included
    // with TemplateId = 0 (no-template sentinel; real template
    // ids start at 1), EvaluatedCount = 0 and null
    // AverageScore/FinalRate - a real computed 0 still surfaces
    // as 0 (Q6.5), never as null.
    // =========================================================

    public class DepartmentSummaryRowDto
    {
        public int DepartmentId { get; set; }

        public string DepartmentName { get; set; } = string.Empty;

        public int TemplateId { get; set; }

        public int EvaluatedCount { get; set; }

        public decimal? AverageScore { get; set; }

        public FinalRate? FinalRate { get; set; }
    }
}
